# Auto-Base Planner (Room Architect)

RimWorld 1.7 room-planning mod with logical furniture placement, drag-to-resize layouts, existing-room auto-fill, tech-adaptive tiers, and custom room variations.

## Features
- **19 vanilla room types** grouped across 4 categories (Production, Living, Storage & Power, Medical & Security) plus a Saved Variations tab.
- **Three placement modes** in one tool (`Architect -> Orders -> Plan Room`): click-stamp in `Small` / `Medium` / `Large` presets, drag any rectangle (`5x5` up to `25x25`) with live ghost preview, or Auto-Fill inside existing walled rooms (including L-shaped rooms) without overwriting existing walls, doors, or furniture.
- **RimWorld-mechanics-aware layouts:** BFS walkability from doors to every station and bed, interaction-cell chairs and adjacent material shelves, shared `ToolCabinet` (max 2) and `VitalsMonitor` coverage, bed-head `EndTable` placement, sealed 3x2 freezer airlocks, exterior `Cooler` exhausts, and area-scaled lighting/heating/cooling.
- **Tech tiers & deferred plans:** `Auto`, `Basic`, `Medium`, and `Rich` tiers adapt stations, doors (`Autodoor` on high-traffic rooms), floors, and lighting. Unresearched or rock-blocked buildings and floors register as pending plans with one-click upgrade and full Undo support.
- **Stone-first stuff resolution & VFE support:** Uses available stone blocks for walls (never auto-spending Steel, Plasteel, Uranium, Gold, Silver, or Jade) and integrates optional Vanilla Furniture Expanded defs when installed.
- **Save, share & customize:** Toggle room modules per room type, save built rooms as reusable variations, and import/export compact variation codes in Mod Settings.
- **Languages:** English and Turkish.

## Installation
1. Download `AutoBasePlanner-v1.0.0.zip` from the Releases page.
2. Extract the `AutoBasePlanner` folder into your RimWorld `Mods` directory.
3. Enable **Auto-Base Planner (Room Architect)** in the RimWorld mod manager and restart.

## Controls
- `Q` / `E`: Rotate room
- `F`: Mirror horizontally
- `R` / `T`: Switch size preset / placement mode
- `Ctrl + Z`: Undo last placement

## Building from Source
```powershell
dotnet build Source/AutoBasePlanner.csproj -p:RimWorldDir="C:\Path\To\RimWorld"
```
Output is written to `1.7/Assemblies/AutoBasePlanner.dll`.
