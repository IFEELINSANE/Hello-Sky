# Hello Sky

A Windows desktop assistant with a floating Direct3D dashboard, keyboard input and optional voice controls. This independent project builds on [ITACHI v0.9.0](https://github.com/techgptoffical/ITACHI). Internal project names retain the upstream namespaces.

## What's different here

- A graphite dashboard with a red and white emblem drawn by a shader. The public interface uses no portrait files.
- Command routing for English, Hindi, Bengali and mixed-language requests. The worker can keep context between a YouTube search, a result selection and a quality request.
- Separate public settings and service communication, plus regression checks for approvals, interruptions and follow-ups.

## Build on Windows

Use a writable folder on Windows 10 x64 (build 19041 or later) or Windows 11 x64. Install the [x64 .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) with Windows Desktop support. The dashboard uses Direct3D 11. The first build requires access to NuGet for dependencies.

From PowerShell in the repository root, run

```powershell
.\build.ps1 -Test
& '.\Hello Sky.bat'
```

The script extracts the fonts, font licenses, cue map and generated sound effects from `assets/Interface.zip`. It publishes the desktop panel, background service, settings and CLI into `app`. Keep that folder inside the project alongside `itachi.root`. After a successful build, double-click **Hello Sky.bat** to launch again. If the launcher reports a missing executable, check the first error from the build script.

## Try a task

Press **Ctrl+Alt+Space** for typed input. Try "Open Notepad" in a clean desktop session. For a browser task, try "Search YouTube for NASA Earth from space", then "Play the first result". If a video is playing, try "Change quality to 144p". Results depend on browser accessibility, the current page, ads and available resolutions. Check the outcome before continuing.

**Ctrl+Alt+V** starts voice input when configured. Local speech recognition requires a compatible Whisper runtime and model. Wake detection needs separate keyword and voice activity models. These files are excluded. Start with typed input while setting up voice. Language support varies with the recognizer and provider.

## Privacy and controls

Run as a standard user. The assistant can operate desktop windows, inspect screen content and use the microphone. Review permissions, wake settings and requested actions carefully. Decline unexpected requests. Online services may receive prompts, audio, screen content or search terms depending on enabled features and may charge fees. Keep credentials in local settings. Never commit a working profile, recording, log or model folder.

## Development

| Folder under src | Responsibility |
| --- | --- |
| Itachi.Core | Shared state, command logic and authorization |
| Itachi.Hands | Desktop and browser interaction |
| Itachi.Service | Task worker, speech and provider connections |
| Itachi.Spatial and Itachi.Shell | Dashboard, shaders and shared Windows rendering code |
| Itachi.Control and Itachi.Cli | Settings and command-line interface |

The build's optional WorkerCheck suite uses isolated data and scripted replies. It checks routing, pending approvals, conversation context and cancellation. Live browser control, microphone accuracy and cloud response quality require separate testing. With compatible local audio models installed under `models/audio`, run `dotnet run --project tests/WakeCheck -c Release -r win-x64` to check wake phrases and silence handling.

## License and credits

See [LICENSE](LICENSE) for the MIT terms and [NOTICE.md](NOTICE.md) for upstream attribution. [Third-party notices](docs/THIRD_PARTY_LICENSES.md) include upstream dependencies and optional components. Package references live in each project file. The two typeface licenses are bundled with the fonts in the interface archive.
