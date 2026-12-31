# QBDrumMap 3.1.0

**English** | [日本語](README.ja.md)

[![MIT License](https://img.shields.io/badge/License-MIT-blue)](LICENSE)
[![.NET 10.0](https://img.shields.io/badge/.NET-10.0-blueviolet)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)
[![Avalonia UI 12.2.1](https://img.shields.io/badge/Avalonia%20UI-12.2.1-purple)](https://www.nuget.org/packages/Avalonia/12.2.1)
[![CommunityToolkit.Mvvm 8.4.2](https://img.shields.io/badge/CommunityToolkit.Mvvm-8.4.2-orange)](https://www.nuget.org/packages/CommunityToolkit.Mvvm/8.4.2)
[![libMidi 2.1.0](https://img.shields.io/badge/libMidi-2.1.0-teal)](https://www.nuget.org/packages/libMidi/2.1.0)
[![libQBAvalonia 2.0.0](https://img.shields.io/badge/libQBAvalonia-2.0.0-slateblue)](https://www.nuget.org/packages/libQBAvalonia/2.0.0)

QBDrumMap is a Windows drum map editor for managing MIDI note assignments and articulations across drum instruments and exporting maps for DAWs. The 3.x series continues the original WPF application with an Avalonia interface.

![The Avalonia Plugin page showing instruments, the selected kit, and its pitch list.](QBDrumMap/Resources/Document/Manual/ja/image/plugin-kit-pitch.png)

**Contents**

- [Downloads and requirements](#downloads-and-requirements)
- [Install, update, and uninstall](#install-update-and-uninstall)
- [Migration from WPF](#migration-from-wpf)
- [Build and test](#build-and-test)

## Features

- Manage plugins, kits, pitches, parts, and articulations in QBD files.
- Compare a reference kit with another kit on the **Parts** page: audition pitches with a chosen velocity, Ctrl+click to hear the reference, and assign or release the selected articulation in place.
- Export Studio One `.pitchlist`, Cubase `.drm`, REAPER Lua scripts, and text `.tsv`, among other formats.
- Use articulation mappings between kits to convert MIDI files in Format 0 or 1 for a different instrument. Set up a Windows MIDI output device to audition notes while editing.
- Drag and drop a converted MIDI file for an individual target kit, or notes unassigned in the source kit, into a DAW or another application. Both drag outputs use MIDI Format 0.

Cubase score-display settings apply to Cubase 14 and later, which use the Dorico engine. Cubase 13 and earlier do not apply these settings. Drum map export and other features have separate compatibility requirements.

## Demo video

This demo introduces QBDrumMap and its map conversion and export workflow using the earlier WPF interface. For the current Avalonia interface and workflow, see the screenshot above and the bundled user guides.

[![QBDrumMap demo recorded with the earlier WPF interface](https://img.youtube.com/vi/dQjmQkXGzZQ/0.jpg)](https://youtu.be/dQjmQkXGzZQ)

[Watch the earlier WPF demo on YouTube](https://youtu.be/dQjmQkXGzZQ)

## Downloads and requirements

Version 3.1.0 is distributed as a framework-dependent Windows x64 release in two ZIP files.

| ZIP | Contents |
| --- | --- |
| Main application | Application, runtime dependencies, bundled Japanese and English guides, and the sample `DrumMap.qbd` |
| Optional language packs | UI translations and guides for seven languages. Install the languages you need. |

**Requirements:** Windows (x64) and the .NET 10 Runtime (x64). The runtime is not included in the download; the .NET Desktop Runtime 10 (x64) also contains it. Supported Windows versions follow the [operating systems supported by .NET 10](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md).

Development and testing are done on Windows 11 (x64). Other Windows versions, including Windows 10, have not been tested.

Download from the Releases page of this repository and check the release version and target architecture before installing.

[GitHub Releases](https://github.com/MinMax25/QBDrumMap/releases) · [.NET 10](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

## Install, update, and uninstall

1. **To install**, extract the main ZIP and run `QBDrumMap.exe`. Keep `Resources/` and the other bundled files in their extracted locations. To carry over settings from the WPF version, [migrate them manually](#migration-from-wpf) before the first launch. Manual migration is not required when updating from an earlier Avalonia version (3.0.x).
2. **To update**, close the app and back up your QBD files and settings. Extract the new main ZIP to a separate folder and install any matching optional language packs. Settings for the same Windows user are stored in `%APPDATA%\QBDrumMap`.
3. **To uninstall**, close the app, move any QBD files or language packs you want to keep, and delete the application folder. You can also delete `%APPDATA%\QBDrumMap` if you no longer need your settings.

## Sample data

The bundled `DrumMap.qbd` contains drum maps, parts, and articulation definitions for instruments such as Addictive Drums 2, BFD3, EZdrummer 3, and Superior Drummer 3. You supply the drum instruments separately. Choose **File > Open** to try the sample. To edit it, copy it to a separate location and open that copy.

Product, kit, and instrument names in the sample are used to identify the products it supports. Those names and trademarks belong to their respective owners.

## User guides and languages

Japanese and English are built in. Select a language on the **Setting** page and choose **Help > User Guide**. If a guide is unavailable in the selected language, the app opens the English guide.

| Culture code | Optional language |
| --- | --- |
| `de-DE` | German |
| `es-ES` | Spanish |
| `fr-FR` | French |
| `ko-KR` | Korean |
| `pt-BR` | Brazilian Portuguese |
| `zh-CN` | Simplified Chinese |
| `zh-TW` | Traditional Chinese |

- **To install a language**, close the app and copy only the desired culture folder from the language pack ZIP into the app's `Languages/` folder. For German, the resource file should be at `Languages/de-DE/QBDrumMap.Resources.resx`. Start the app and select the language on the **Setting** page.
- **To update or remove a language**, close the app and replace or delete only its culture folder. If you remove the selected pack, the app switches to English and shows a notice the next time it starts.

Some UI text in optional languages may be clipped because translations can be longer. You can clone the public source for your version, adjust the layout, and build it yourself.

[Language pack details](QBDrumMap/Languages/README.md) · [Build and test](#build-and-test)

## Migration from WPF

These steps apply when migrating from WPF to Avalonia. QBD and `Setting.toml` compatibility was checked between WPF version 2.1.0 and Avalonia version 3.0.0. Both versions were able to open and save QBD files. Saving a QBD file with LF line endings in 3.0.0 changes them to CRLF. Back up your QBD files before opening them in Avalonia.

1. Close both the WPF and Avalonia versions. If you copy settings while either app is running, the file may be overwritten when it exits.
2. Back up `Setting.toml` from the folder containing the WPF executable. If `%APPDATA%\QBDrumMap\Setting.toml` already exists, back it up separately.
3. If you use an optional language, place the language pack matching your Avalonia version in the new app's `Languages/` folder before launching it. Without that pack, the saved language switches to English. Compatibility with the earlier WPF language packs is unverified.
4. Copy the WPF `Setting.toml` to `%APPDATA%\QBDrumMap`, then launch the Avalonia version and check your settings and Part Name Dictionary. The dictionary is carried over with the settings. An empty dictionary is filled with default entries.

In **Plugin Options**, check that the MIDI devices you need are selected and shown as connected. The input device and fixed input pitch are stored in `Setting.toml`. The output device and channel are saved per plugin in the QBD file. Save the QBD file after changing the output settings. The sample has no MIDI output device selected.

Version 3.0.0 cannot read `Setting.json` from version 1.x. Re-enter your settings and Part Name Dictionary on the **Setting** page.

For post-migration checks and recovery, start the Avalonia version, choose **Help > User Guide**, and open **Moving from earlier versions** in the contents.

## Build and test

On Windows x64, use a .NET SDK that can target .NET 10. Selecting the Microsoft.Testing.Platform runner on the command line requires .NET SDK 10 or later. The restore, build, and test commands below were verified using .NET SDK 11.0.100. [dotnet test runner configuration](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test)

Clone the public repository, check out the tag for the version you want (`v3.1.0` for 3.1.0), and run the following commands from the repository root.

```powershell
git clone https://github.com/MinMax25/QBDrumMap.git
cd QBDrumMap
git checkout v3.1.0
```

The main dependencies are Avalonia 12.2.1, CommunityToolkit.Mvvm 8.4.2, libQBAvalonia 2.0.0, and libMidi 2.1.0. NuGet restores the dependencies declared in the project files. [App project](QBDrumMap/QBDrumMap.csproj) · [Developer overview](docs/Overview.md)

```powershell
dotnet restore QBDrumMap.sln --source https://api.nuget.org/v3/index.json
dotnet build QBDrumMap.sln -c Debug --no-restore
dotnet build QBDrumMap.sln -c Release --no-restore
```

The solution contains one app project and one xUnit v3 test project. The root `global.json` selects Microsoft.Testing.Platform for `dotnet test`. After building, run these commands in the same directory. [Test project](tests/QbdTests/UnitTest.csproj) · [global.json](global.json)

```powershell
dotnet test --project tests/QbdTests/UnitTest.csproj -c Debug --no-build
dotnet test --project tests/QbdTests/UnitTest.csproj -c Release --no-build
```

## Development documentation

- [Overview and dependencies](docs/Overview.md)
- [Architecture](docs/Architecture.md)
- [Navigation and page lifetime](docs/Navigation.md)
- [Settings](docs/Settings.md)
- [Localization and language packs](docs/Localization.md)
- [Icon reference](docs/IconList.md)

## License and disclaimer

QBDrumMap itself is free software under the MIT License (Copyright (c) 2025-2026 Min Max). That license does not cover bundled third-party libraries and assets, which remain subject to their own terms. The terms for third-party libraries are listed in the [Third-Party Notices](QBDrumMap/Resources/ThirdPartyNotices.txt). The QBDrumMap license is also available under **Help > About QBDrumMap**.

This product includes DNG technology under license by Adobe Systems Incorporated.

Use this software at your own risk and expense. The author and provider assume no responsibility for defects or damages arising from use of the software. Distribution may end without prior notice.

[License text](LICENSE) · [Third-Party Notices](QBDrumMap/Resources/ThirdPartyNotices.txt)
