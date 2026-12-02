// Lists every type with its fields, properties and methods (with signatures) from a .NET assembly.
// Usage: AsmDump <dll> [filter-regex]
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;

var pe = new PEReader(File.OpenRead(args[0]));
var md = pe.GetMetadataReader();
var filter = args.Length > 1 ? new Regex(args[1], RegexOptions.IgnoreCase) : null;
var prov = new Sig(md);
foreach (var th in md.TypeDefinitions)
{
    var t = md.GetTypeDefinition(th);
    string ns = md.GetString(t.Namespace), name = md.GetString(t.Name);
    string full = (ns.Length > 0 ? ns + "." : "") + name;
    if (!t.GetDeclaringType().IsNil) full = "  +" + full;
    string baseName = "";
    if (!t.BaseType.IsNil) baseName = " : " + prov.TypeName(t.BaseType);
    var lines = new List<string>();
    foreach (var fh in t.GetFields()) { var f = md.GetFieldDefinition(fh); var fn = md.GetString(f.Name); if (fn.StartsWith("NativeFieldInfoPtr_") || fn.StartsWith("NativeMethodInfoPtr_")) continue; lines.Add($"    F {f.DecodeSignature(prov, null)} {fn}"); }
    foreach (var ph in t.GetProperties()) { var p = md.GetPropertyDefinition(ph); var ps = p.DecodeSignature(prov, null); lines.Add($"    P {ps.ReturnType} {md.GetString(p.Name)}"); }
    foreach (var mh in t.GetMethods()) { var m = md.GetMethodDefinition(mh); var s = m.DecodeSignature(prov, null);
        lines.Add($"    M {s.ReturnType} {md.GetString(m.Name)}({string.Join(", ", s.ParameterTypes)})"); }
    string head = $"{full}{baseName}";
    if (filter == null || filter.IsMatch(head) || lines.Any(l => filter.IsMatch(l)))
    { Console.WriteLine(head); foreach (var l in lines) if (filter == null || filter.IsMatch(head) || filter.IsMatch(l)) Console.WriteLine(l); }
}

class Sig : ISignatureTypeProvider<string, object>
{
    readonly MetadataReader md; public Sig(MetadataReader m) => md = m;
    public string TypeName(EntityHandle h) => h.Kind switch {
        HandleKind.TypeDefinition => md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)h).Name),
        HandleKind.TypeReference => md.GetString(md.GetTypeReference((TypeReferenceHandle)h).Name),
        HandleKind.TypeSpecification => md.GetTypeSpecification((TypeSpecificationHandle)h).DecodeSignature(this, null),
        _ => "?" };
    public string GetArrayType(string e, ArrayShape s) => e + "[,]";
    public string GetByReferenceType(string e) => "ref " + e;
    public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr";
    public string GetGenericInstantiation(string g, System.Collections.Immutable.ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
    public string GetGenericMethodParameter(object c, int i) => "!!" + i;
    public string GetGenericTypeParameter(object c, int i) => "!" + i;
    public string GetModifiedType(string m, string u, bool r) => u;
    public string GetPinnedType(string e) => e;
    public string GetPointerType(string e) => e + "*";
    public string GetPrimitiveType(PrimitiveTypeCode t) => t.ToString().ToLower();
    public string GetSZArrayType(string e) => e + "[]";
    public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => r.GetString(r.GetTypeDefinition(h).Name);
    public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => r.GetString(r.GetTypeReference(h).Name);
    public string GetTypeFromSpecification(MetadataReader r, object c, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, c);
}
