# Credits

## AOSharp - the foundation

RTMsharp is built on **AOSharp**, the plugin framework for Anarchy Online by **Tyler Delmus and the
AOSharp contributors** (<https://gitlab.com/never-knows-best/aosharp>). AOSharp's developers shared it
openly for others to use and build on. The foundation, and the credit for it, belong to them.

RTMsharp uses AOSharp's runtime unchanged, from an AOSharp Release build, kept in `libs\`:

- `AOSharp.Bootstrap.dll` (+ `.config`) - the entry point injected into the game, and the IPC server
- `AOSharp.Common.dll` - shared AOSharp data model (a bootstrap dependency)
- `AOSharp.Core.dll` (+ `.config`) - the plugin SDK the bootstrap loads (kept in `plugins\`)

It also follows AOSharp's `config.json` format (plugins keyed by the DLL's MD5, profiles named like the
characters), its injection sequence and its Large Address Aware tweak, so existing AOSharp plugins and
configs work as they are. RTMsharp is an independent launcher on top of AOSharp, not made or supported
by the AOSharp developers.

RTMsharp's own code (the launcher window, UI and services) is written from scratch; no AOSharp source
code, XAML, logos or artwork was copied. The dark theme is plain WPF, not MahApps.Metro.

## Other libraries

Bundled in `libs\` and in the release zip (authors and licenses in `THIRD-PARTY-NOTICES.txt`):

- EasyHook (`EasyHook.dll`, `EasyHook32.dll`, `EasyHook32Svc.exe`, `EasyLoad32.dll`) - injection and hooking, MIT
- Newtonsoft.Json - configuration serialization, MIT
- Serilog + sinks (File, Console, Debug) - logging used by the bootstrap, Apache 2.0
- HtmlAgilityPack - an AOSharp dependency, MIT
- `System.Memory`, `System.Buffers`, `System.Runtime.CompilerServices.Unsafe`,
  `System.Threading.Tasks.Extensions`, `System.Diagnostics.DiagnosticSource`,
  `System.Threading.Channels`, `System.Numerics.Vectors` - .NET dependencies of the bootstrap, MIT
