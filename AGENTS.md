# Repository Guidelines

## Project Structure

This repository is a small C# class library for the CosmicClone Hollow Knight mod. Keep the mod entry point and menu in `CosmicCloneMod.cs`, replay and visual lifecycle logic in `CloneController.cs`, settings in `GlobalSettings.cs`, and collision handling in `CloneDamageTrigger.cs`. The SDK project and Linux build notes live in `CosmicClone.csproj` and `README.md`.

## Build and Install

Run `dotnet build -p:HollowKnightRefs="/path/to/hollow_knight_Data/Managed"` from the repository root. The project targets .NET Framework 4.7.2 and uses `Microsoft.NETFramework.ReferenceAssemblies` for Linux builds. It references game assemblies from the `HollowKnightRefs` property and copies `CosmicClone.dll` into the game's `Mods/CosmicClone` directory when that managed folder is available. You can also set the `HOLLOW_KNIGHT_MANAGED` environment variable. Windows PowerShell users can pass the Steam Managed folder as `-p:HollowKnightRefs="C:\Program Files (x86)\Steam\steamapps\common\Hollow Knight\hollow_knight_Data\Managed"`.

## Style and Changes

Use C# 7.3 syntax to match the project configuration. Use four spaces for indentation, PascalCase for types and public members, and camelCase for local variables and private fields (with a leading underscore for fields). Keep game-specific behavior in focused classes and avoid adding external mod dependencies.

## Testing

No automated test project is configured. Build after code changes, then verify gameplay behavior in Hollow Knight for replay timing, transitions, pause states, menu settings, and collision handling. Do not claim a runtime behavior is verified based on compilation alone.

## Commits and Pull Requests

Use short, imperative commit subjects that describe one change, such as `Preserve clone buffer during pause`. Pull requests should explain the gameplay change, list build or in-game checks performed, link relevant issues, and include screenshots for visible changes when useful.

## Configuration and Security

Keep local paths in project properties and do not commit credentials or personal configuration. Game DLLs are build references and should remain external to this repository.
