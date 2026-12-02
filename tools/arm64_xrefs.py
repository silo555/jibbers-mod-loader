#!/usr/bin/env python3
"""Static arm64 helper for a thin Mach-O GameAssembly.dylib.

Usage:
  arm64_xrefs.py <dylib> targets <addr|_export> [...]   list b/bl targets of the function, in order
  arm64_xrefs.py <dylib> func <addr>                     function start/end containing addr
  arm64_xrefs.py <dylib> chain                           walk the chains MelonLoader needs
"""
import struct, sys, bisect

LC_SEGMENT_64, LC_SYMTAB, LC_FUNCTION_STARTS = 0x19, 0x2, 0x26


class MachO:
    def __init__(self, path):
        self.data = open(path, 'rb').read()
        magic, cputype, _, _, ncmds, _, _, _ = struct.unpack_from('<IiiIIIII', self.data, 0)
        assert magic == 0xFEEDFACF, 'expected a thin 64-bit Mach-O'
        off = 32
        self.segments = []
        fs = None
        symtab = None
        for _ in range(ncmds):
            cmd, size = struct.unpack_from('<II', self.data, off)
            if cmd == LC_SEGMENT_64:
                name = self.data[off + 8:off + 24].rstrip(b'\0').decode()
                vmaddr, vmsize, fileoff, filesize = struct.unpack_from('<QQQQ', self.data, off + 24)
                self.segments.append((name, vmaddr, vmsize, fileoff, filesize))
            elif cmd == LC_FUNCTION_STARTS:
                fs = struct.unpack_from('<II', self.data, off + 8)
            elif cmd == LC_SYMTAB:
                symtab = struct.unpack_from('<IIII', self.data, off + 8)
            off += size
        text = next(s for s in self.segments if s[0] == '__TEXT')
        self.text_vm, self.text_fileoff = text[1], text[3]
        # function starts: uleb128 deltas, first relative to __TEXT vmaddr
        starts, addr, (doff, dsize) = [], self.text_vm, fs
        p, end = doff, doff + dsize
        while p < end:
            v, shift = 0, 0
            while True:
                b = self.data[p]; p += 1
                v |= (b & 0x7F) << shift; shift += 7
                if b < 0x80: break
            if v == 0: break
            addr += v
            starts.append(addr)
        self.starts = starts
        self.exports = {}
        symoff, nsyms, stroff, _ = symtab
        for i in range(nsyms):
            strx, ntype, sect, desc, value = struct.unpack_from('<IBBHQ', self.data, symoff + i * 16)
            if sect:
                nm = self.data[stroff + strx:self.data.index(b'\0', stroff + strx)].decode()
                self.exports[nm] = value

    def word(self, vm):
        return struct.unpack_from('<I', self.data, vm - self.text_vm + self.text_fileoff)[0]

    def func(self, vm):
        i = bisect.bisect_right(self.starts, vm) - 1
        return self.starts[i], self.starts[i + 1] if i + 1 < len(self.starts) else None

    def targets(self, vm):
        """b/bl targets inside the function containing vm, in address order (like Il2CppInterop JumpTargets)."""
        start, end = self.func(vm)
        out = []
        for a in range(start, end, 4):
            w = self.word(a)
            if (w & 0x7C000000) == 0x14000000:  # B or BL imm26
                off = ((w & 0x03FFFFFF) << 38) >> 36
                off = off - (1 << 28) if off >= (1 << 27) else off
                t = a + off
                if not (start <= t < end):  # skip branches inside the same function
                    out.append(('bl' if w & 0x80000000 else 'b', a, t))
        return out


def resolve(m, s):
    return m.exports[s] if s.startswith('_') else int(s, 16)


def show(m, label, vm):
    s, e = m.func(vm)
    print(f'{label}: 0x{vm:x}  func [0x{s:x}, 0x{e:x}) size {e - s}')


def chain(m):
    def tg(vm):
        return [t for _, _, t in m.targets(vm)]

    for exp in ['_il2cpp_class_from_name', '_il2cpp_class_from_il2cpp_type', '_il2cpp_class_has_references']:
        t = tg(m.exports[exp])
        print(exp, '->', [hex(x) for x in t])
        if t: show(m, '  target', t[0])

    gv = tg(m.exports['_il2cpp_object_get_virtual_method'])
    print('_il2cpp_object_get_virtual_method ->', [hex(x) for x in gv])
    ov = gv[0]; show(m, '  Object::GetVirtualMethod', ov)
    ovt = tg(ov); print('  its targets', [hex(x) for x in ovt])
    for cand in ovt:
        sub = tg(cand)
        s, e = m.func(cand)
        print(f'    0x{cand:x} size {e - s} -> {[hex(x) for x in sub]}')
        for x in sub:
            xs, xe = m.func(x); print(f'        0x{x:x} size {xe - xs}')

    sv = tg(m.exports['_il2cpp_field_static_get_value'])
    print('_il2cpp_field_static_get_value ->', [hex(x) for x in sv])
    show(m, '  Field::StaticGetValue', sv[0])
    svt = tg(sv[0]); print('  its targets', [hex(x) for x in svt])
    for cand in svt:
        sub = tg(cand); s, e = m.func(cand)
        print(f'    0x{cand:x} size {e - s} -> {[hex(x) for x in sub]}')


if __name__ == '__main__':
    m = MachO(sys.argv[1])
    cmd = sys.argv[2]
    print(f'{len(m.starts)} function starts, {len(m.exports)} exported symbols')
    if cmd == 'targets':
        for s in sys.argv[3:]:
            show(m, s, resolve(m, s))
            for kind, at, t in m.targets(resolve(m, s)):
                print(f'  {kind} @0x{at:x} -> 0x{t:x}')
    elif cmd == 'func':
        show(m, 'addr', int(sys.argv[3], 16))
    elif cmd == 'chain':
        chain(m)
