# Third-party software

The MIT license in `LICENSE` covers this repo's own code: JibbersCore, the manager, the mods, the build scripts and the tools.

The manager app's release zip also bundles, unmodified unless noted:

| Component | License | Notes |
|---|---|---|
| [MelonLoader](https://github.com/LavaGang/MelonLoader), via the [MelonLoader-AppleSilicon](https://github.com/Igorchk/MelonLoader-AppleSilicon) fork v0.7.4-hotfix5 | Apache-2.0 | `MelonLoader.dll` is rebuilt with `loader/patches/0001-*.patch` (also Apache-2.0). Its license and notice ship in `payload/MelonLoader/Documentation/`. |
| Il2CppInterop, Cpp2IL, HarmonyX, MonoMod and the other MelonLoader dependencies | Their own licenses (LGPL-3.0, MIT) | Shipped as MelonLoader ships them. |

No game files are included. Jibbers is © GWorks. This project isn't affiliated with or endorsed by GWorks or Valve.
