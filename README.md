# Passive HP and Ichor Regen 1.1.0

This is the source for the Windows editor in [CODE VEIN mod 835](https://www.nexusmods.com/codevein/mods/835). The mod adds configurable HP and Ichor regeneration for offline play.

The nine files under [Source](Source) are identical to the ones in the Nexus release archive. This source package omits the prebuilt executable. The reference to that executable in [BUILD.txt](Source/BUILD.txt) refers to the original Nexus download.

## Build the editor

1. Use 64-bit Windows with .NET Framework 4.8 and the Framework C# compiler. Building the editor does not require the game or Steam.
2. Download or clone the source tree. Extract it if necessary and open **Command Prompt** in the **Source** directory containing App.cs.
3. Run these two commands.

```bat
set "FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
"%FX%\csc.exe" /target:winexe /main:Program /win32icon:Regen.ico /out:Rebuilt.exe /nologo /optimize+ /platform:x64 /codepage:65001 /r:System.Xaml.dll /r:"%FX%\WPF\PresentationFramework.dll" /r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\WindowsBase.dll" /resource:Editor.xaml,Editor.xaml /resource:same.delta,same.delta /resource:dual.delta,dual.delta Pak.cs GameData.cs Layouts.cs App.cs
```

The compiler writes **Rebuilt.exe** in the Source directory. The verification build uses a different output name from the release. Its file hash will differ. No additional packages or downloads are required to compile it.

## What the program does

- [App.cs](Source/App.cs) and [Editor.xaml](Source/Editor.xaml) provide the settings window. The icon is Regen.ico.
- [GameData.cs](Source/GameData.cs) looks for Steam libraries and allows manual game selection via the editor. It reads a game archive and checks hashes before generating the mod locally.
- The two .delta resources contain binary patch instructions. The editor uses same.delta for a shared timer and dual.delta for separate intervals or disabled effects. [BUILD.txt](Source/BUILD.txt) describes their format.
- [Layouts.cs](Source/Layouts.cs) defines value locations. [Pak.cs](Source/Pak.cs) checks for running game processes by name, validates the configuration and saves the mod while the game is closed.

The editor reads the original game archive without modifying it. On installation or save, it writes PassiveRegen_HP_Ichor_P.pak under CodeVein\Content\Paks\~Mods, using a temporary file and keeping the previous mod as a .pak.bak backup when replacing it. The editor has no network functionality and does not access save files.

## Original release identifiers

These SHA-256 values refer to the Nexus release, which is separate from this source package.

| File | SHA-256 |
| --- | --- |
| CodeVein-Passive-Regen-1.1.0.zip | 51df0b3b6d0997a1d530b83f8068298e8389a12c43be02e433a9f7e2f1be981e |
| PassiveRegen.exe | 2a124b4b847b78b8c9970bc2878e48328f07d81c9ec2a2be1735ca05ab0b39d3 |
