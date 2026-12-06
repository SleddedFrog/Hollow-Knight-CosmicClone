# CosmicClone

**Version:** v1.0.0  
**Game version:** Hollow Knight 1.5.78.11833

CosmicClone creates up to five shadow copies that replay the Knight's movement, facing, animation, nail attacks, and spells with configurable delays. Clones can damage enemies, harm or be pogoed by the player, and produce shadow audio and particle effects. The in-game menu controls clone count, spawn delay, spacing, damage, color, and whether the mod is enabled.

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

## Install

Copy `CosmicClone.dll` from the build output to `hollow_knight_Data/Managed/Mods/CosmicClone/`, then restart the game so Lumafly loads it.

## License

This project is released under the MIT License. See [LICENSE](LICENSE).

## Contributors

- **SleddedFrog** — creator and maintainer
- **Codex** — development assistance
