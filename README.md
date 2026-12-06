# CosmicClone

**Version:** v1.0.0  
**Game version:** Hollow Knight 1.5.78.11833

**DISCLAIMER**
---------------------------------------
**This mod is not affiliated with Team Cherry or Hollow Knight, it is a fan-made mod. This mod has been made with use of AI.**


If you plan on using this mods in video’s: Credit me, and place the link to This github in the description.
---------------------------------------

CosmicClone is a mod for Team Cherry's Hollow Knight that creates up to five shadow copies that replay the Knight's movement, facing, animation, nail attacks, and spells with configurable delays. Clones can damage enemies, harm or be pogoed by the player, and produce shadow audio and particle effects. The in-game menu controls clone count, spawn delay, spacing, damage, color, and whether the mod is enabled.

## Build on Linux

Install the .NET SDK and Hollow Knight. Point `HollowKnightRefs` at the game's `hollow_knight_Data/Managed` folder, which contains the game's managed assemblies and Modding API. For a typical Steam install, run:

```sh
dotnet build -p:HollowKnightRefs="$HOME/.steam/steam/steamapps/common/Hollow Knight/hollow_knight_Data/Managed"
```

If Steam is installed in another location, replace that path with your own. The project targets .NET Framework 4.7.2, uses `Microsoft.NETFramework.ReferenceAssemblies` for Linux builds, and does not include game DLLs. When the managed folder is found, the build copies `CosmicClone.dll` to its `Mods/CosmicClone/` directory. You can also set the `HOLLOW_KNIGHT_MANAGED` environment variable instead of passing the MSBuild property.

## Build on Windows

Install the .NET SDK and Hollow Knight, then run this in PowerShell from the repository folder (adjust the Steam path if needed):

```powershell
dotnet build -p:HollowKnightRefs="C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight\hollow_knight_Data\Managed"
```

Alternatively, set the path once for the current PowerShell session and run `dotnet build`:

```powershell
$env:HOLLOW_KNIGHT_MANAGED = "C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight\hollow_knight_Data\Managed"
dotnet build
```

The build copies the mod into `hollow_knight_Data/Managed/Mods/CosmicClone/` when the game assemblies are found.

## Manually install with Lumafly

Download `CosmicClone-v1.0.0.zip` from the [GitHub Releases](../../releases) page. The archive contains `CosmicClone.dll` for Lumafly's manual installer. Install the Modding API through Lumafly first if it is not already installed.

## Install with Lumafly

Search up: “CosmicClone” under the mods tab of lumafly and press install. After that, the mod will be installed and you will be ready to play it!

### Windows

1. Open Lumafly and select your Hollow Knight installation.
2. Choose **Manually Install** (or **Install Mod Manually**) and select the downloaded ZIP.
3. Make sure CosmicClone is enabled, then launch Hollow Knight.

If Lumafly cannot write to a Steam folder under `Program Files`, close it and reopen it with **Run as administrator**.

### Linux

1. Open Lumafly and select your Hollow Knight Steam installation.
2. Choose **Manually Install** (or **Install Mod Manually**) and select the downloaded ZIP.
3. Make sure CosmicClone is enabled, then launch Hollow Knight.

Run Lumafly as your normal user. If it cannot write to the game folder, check that your Steam library is owned by your user instead of running Lumafly with `sudo`.

Lumafly's [manual installation feature](https://github.com/TheMulhima/Lumafly) accepts mod DLL/ZIP packages. As a fallback, extract the archive and copy `CosmicClone.dll` into `hollow_knight_Data/Managed/Mods/CosmicClone/` yourself.

## License

This project is released under the MIT License. See [LICENSE](LICENSE).

## Contributors

- **SleddedFrog** — creator and maintainer
- **Codex** — development assistance
