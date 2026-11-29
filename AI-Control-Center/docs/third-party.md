# Third-party review for v1.5

The release inventory covers the application and fixture C# sources, project references, PowerShell scripts, runtime configuration, screenshots, documentation, and packaged binary. The project has no NuGet references, vendored libraries, external image assets, or bundled service installers. The screenshots show the controller's own Windows Forms interface with a clean profile.

| Component | Use in the controller or tests | What ships |
| --- | --- | --- |
| Windows and .NET Framework | Windows Forms, system drawing, process management, networking, registry, and native Windows APIs | Controller code and a runtime configuration file. The operating system supplies the framework, system fonts, icons, and native libraries. |
| SillyTavern, Ollama, ComfyUI, and Tailscale | Detect and operate existing installations through processes, local endpoints, and command-line interfaces | Integration code. The services, models, and their content remain separate installations. |
| Chrome, Git, WinGet, Python, Node.js, and NVIDIA utilities | Used when installed for browser launching, updates, execution, testing, or metrics | Invocation code and project-authored test fixtures. No third-party executable is redistributed. |

The build and packaging inventory identified no third-party component requiring a separate redistribution notice in these archives. MIT covers this project's code and accompanying documentation. Independently installed products retain their own licenses and trademarks.

License reference: https://opensource.org/license/mit
