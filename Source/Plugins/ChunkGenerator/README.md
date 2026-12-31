# Chunk Generator

An Ultimate Doom Builder plugin that fills the sectors you select with generated caves,
outdoor terrain or rooms, plus monsters, items and decorations. It works inside the outline
you drew, instead of generating a whole map.

## Using it

1. Draw a sector and attach whatever should lead into it: halls, doors, windows.
2. Select the sector (or several) in Sectors mode.
3. Choose **Edit > Generate Chunk in Selected Sectors...**, or use the toolbar button.
   You can bind a key to it under **Preferences > Controls**.
4. Change options until the preview looks right. **New seed** rerolls the layout.
5. Press **Generate**. One **Undo** removes the whole chunk.

In the preview, green lines are halls, orange lines are doors and blue lines are windows.

## How it treats what is already there

| Line on the sector's edge | Treated as |
|---|---|
| One-sided, no action or tag | Wall. It can be buried behind rock. |
| One-sided with an action or tag (switches) | Kept clear. |
| Two-sided, walkable | Hall. Kept open and reachable. |
| Two-sided with an action or tag, or the far side is closed | Door. Kept open in front. |
| Two-sided, impassable, too low or too high to walk through | Window. Kept clear. |

Sectors and things already inside the selected sector are built around.
Monsters are not placed within 448 units of a player start.

## Options

| Option | Effect |
|---|---|
| Style | Cave, Terrain or Rooms |
| Theme | Tech, Urban, Hell, Alien jungle, Alien desert, Alien neon, or match the selected sector |
| Detail | Size of the pieces |
| Rock / Outcrops / Room count | How much is put in the space |
| Height changes, Liquid | Variation in floor height, and pools or ponds |
| Open sky | Sky ceiling |
| Working doors | Rooms only: real doors in some doorways |
| Doorway space | Distance kept clear in front of doors and halls |
| Monsters, Toughest, Items, Decorations | What gets placed |

Monsters get skill flags, so easier skills have fewer of them.

## Alien themes

These follow the look of *Ancient Aliens* by skillsaw: jungle ruins with groves of trees and water,
a desert temple, and neon tech. Only texture names are used. To get the intended textures and
leafy trees, add a resource that has them under **File > Map Options**; otherwise stock Doom 2
textures are used. The authors of *Ancient Aliens* ask that maps reuse its textures through the
separate **aa-tex** pack, not the megawad itself.

The themes retexture what is generated. The walls of your own sector keep their textures.

## Custom textures

**Custom textures...** generates options for walls, two floors and steps with a local image
model. Pick a surface, describe the material, press **Generate 4 options** and click the one you
want. Each is shown two by two so that seams would show, and floors appear in the map preview.

It needs:

* An image server with the Automatic1111 style `txt2img` interface. For seamless results it has
  to be started with tiling on. With [GenerativeWorkbench](https://github.com/kodan50/GenerativeWorkbench)
  and its Z-Image Turbo model installed, run
  `start-texture-server.cmd "path\to\GenerativeWorkbench\ImageGen"` from this folder. The dialog
  uses `http://127.0.0.1:8197` unless you change it.
* A ZDoom-based game configuration, such as *GZDoom: Doom 2*, and a saved map.

On **Generate**, the chosen textures are saved to `<map name>_textures.wad` next to your map and
added to the map's resources. Keep that file with the map. Boom and vanilla formats are not
supported for custom textures.

## Limitations

* Sectors with self-referencing lines, unclosed sectors and sectors under 56 units high are refused.
* In a small sector the doorway space is reduced, and the dialog says so.
* If parts of your outline are too narrow to walk through, the dialog warns you. It cannot widen them.
* Big, detailed chunks can exceed vanilla Doom's rendering limits (visplanes and similar).
  Nothing checks for that. Use a limit-removing port, or lower **Detail**.
* Textures and things are chosen for Doom 2. Doom 1, Heretic, Hexen and Strife are not supported.
* Tested with Freedoom: Phase 2 in Doom format and UDMF. Not tested in Hexen format, under Mono,
  or with the commercial Doom 2 IWAD.

## Building and testing

The project is part of `BuilderRelease.slnf` and builds with the rest of the editor.
The generator in `Core/` does not depend on the editor and has its own tests:

    Source\Tests\ChunkGeneratorTests\run-tests.cmd

Optional arguments are the number of seeds per shape and the number of random outlines,
for example `run-tests.cmd 40 8000`. Preview images are written to `bin\previews`.

## Credits

The cave algorithm, the themes and the monster mix are adapted from
[Oblige](http://oblige.sourceforge.net/) by Andrew Apted and contributors, which is licensed
under the GNU GPL version 2 or later. This plugin is distributed under the GPL version 3,
like Ultimate Doom Builder.
