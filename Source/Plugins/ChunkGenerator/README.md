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

## Overhauling rooms you already have

Select the sectors in Sectors mode and choose **Edit > Overhaul Selected Sectors...**. The outline,
heights, doorways and things stay. Textures are swapped for the theme's, the same way across all
the selected sectors, and detail is added inside them: ribs along walls, raised floor borders or
liquid channels, a raised ceiling with beams and light panels, and pillars in large spaces. Choose
the theme **Match sector** to keep your textures and only add detail. One **Undo** reverts it.

Sectors that are tagged, have a sector special or are under 56 units high only get new textures.
Doors, switches and liquid textures are left alone, as are lines with actions. Borders and channels
follow a 32 unit grid, so along slanted walls they come out stepped.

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
| Style | Cave, Terrain, Rooms, Pool room or Storage |
| Theme | Tech, Urban, Hell, Alien jungle, Alien desert, Alien neon, Pool, or match the selected sector |
| Detail | Size of the pieces |
| Rock / Outcrops / Room count | How much is put in the space |
| Height changes, Liquid | Variation in floor height, and pools or ponds |
| Open sky | Sky ceiling |
| Working doors | Rooms only: real doors in some doorways |
| Doorway space | Distance kept clear in front of doors and halls |
| Monsters, Toughest, Items, Decorations | What gets placed |

Monsters get skill flags, so easier skills have fewer of them.

## Rooms and doors

In the Rooms style, bigger rooms tend to have higher ceilings and smaller ones lower, with some
chance mixed in; **Height changes** sets how far they differ. A door is never taller than its
picture: where the ceiling is higher, the doorway gets a frame, so the texture does not repeat.

## Alien themes

These follow the look of *Ancient Aliens* by skillsaw: jungle ruins with groves of trees and water,
a desert temple, and neon tech. Only texture names are used. To get the intended textures and
leafy trees, add a resource that has them under **File > Map Options**; otherwise stock Doom 2
textures are used. The authors of *Ancient Aliens* ask that maps reuse its textures through the
separate **aa-tex** pack, not the megawad itself.

The themes retexture what is generated. The walls of your own sector keep their textures.

## Labyrinth and water

The style **Labyrinth** is a maze of 128 wide passages with 64 thick walls. **Dead ends** makes it
more of a true maze when high and gives more ways round when low, and **Tall chambers** sets how
many junctions rise 96 above the rest.

**Water** floods any style except pool rooms. **Wading** is 32 deep. **Underwater** fills
everything to just under the ceiling, tints it blue, leaves out doors and drops a few radiation
suits, which stop you drowning in GZDoom. In a labyrinth the tall chambers hold air to breathe.
Swimming needs a UDMF map, and jumping and looking up and down help in play.

## Storage

The style **Storage** fills a sector with a warehouse, with the proportions of the crate halls in
the first Doom games: jagged piles of crates on a 64 unit grid with narrow aisles, most reaching
128 units, and loose boxes 16, 32 or 64 high. Your floor, ceiling and walls stay as they are. The
**Crate piles**, **Stack height** and **Loose crates** sliders shape it. It looks best in a sector
128 units high with its corners on the 64 unit grid.

## Building beyond a line

Select **one line** in Linedefs mode and choose **Edit > Generate Area Beyond Line...** to build
new rooms out into empty space:

* On a **one-sided wall**, a way through is cut (up to 128 wide), with a door if you like.
* On a **door that leads nowhere**, or on the far wall of its door sector, the area is built
  behind the door.

Choose how wide and deep the area may be and how ragged its outline is, then the usual window
opens for style, theme, how crowded it is, monsters and items. The new area stays on the far side
of the line and at least 16 units from everything already on the map. The line must run straight
north-south or east-west. Cancelling leaves the map as it was, and one **Undo** removes the lot.

## Pool rooms

Choose the style **Pool room** to turn a sector into a tiled hall of water, after the look of
*PoolDooms* by RaZZoR. The whole sector is retiled: a walkway round the walls, rounded basins that
step down 24 units at a time, pillars, and a raised ceiling with light openings (sky with **Open
sky**). The **Pillars**, **Pool depth** and **Pool size** sliders shape it.

The tile textures are drawn by the plugin itself, so they are original and need no image server.
They are stored inside the map's WAD, which needs a ZDoom-based configuration and a saved
map; otherwise stock textures stand in. In UDMF the water is a swimmable 3D floor, described by a
small control sector that the plugin adds to the right of the map. Other formats get water
textures on the pool floors.

## Hell theme

Marble, flesh and wood, and black stone, red rock and lava after *Deus Vult* and *Speed of Doom*.
Rooms may hold a stepped altar, sometimes in a moat, with an evil eye or candelabra on top.
Bodies hang from indoor ceilings, and open ground grows clumps of dead trees and the impaled.
It works with stock Doom 2 textures; with either of those two loaded as a resource, a few of their
textures are used too. The red sky seen in those maps is a map setting, not something the theme
changes.

## Custom textures

**Edit > Texture Workshop...**, or **Custom textures...** in the generator, is one window for
making and using your own textures:

* Describe a material and press **Generate new textures** for up to 12 at a time.
* Select one to see it large, two by two so that seams show. **Make variations** starts from it,
  following the description and the close/far slider.
* **Brightness** and **Color** make a recolored copy, with no image model needed.
* **Import picture...**, **Export PNG...** and **Delete** manage the library. Everything generated
  or imported is kept, in `%APPDATA%\ChunkGenerator\textures`.
* **Add to map** stores the texture in the map, so that you can paint with it by hand.
* From the generator, press **Walls**, **Floor**, **Second floor** or **Steps** to use the selected
  texture for that surface, then **Use these**.

Pictures come from whichever of these is found first, when you press **Generate 4 options**:

1. A server already answering at the dialog's address, with the Automatic1111 style `txt2img` and
   `img2img` interface.
2. An installed [GenerativeWorkbench](https://github.com/kodan50/GenerativeWorkbench) with an image
   model (`workbench install z-image-turbo`). The plugin asks it to start the model with tiling on.
3. An `ImageGen` folder holding the image program and the Z-Image Turbo model. The usual places are
   searched, and **Model folder...** sets another one.

A server the plugin started is stopped when the editor closes; others are left alone. Without any
of these, everything else still works with Doom textures. Custom textures also need a ZDoom-based
game configuration, such as *GZDoom: Doom 2*, and a saved map.

On **Generate**, the chosen textures are stored inside your map's WAD, so they travel with it.
The file as it was is kept beside it as `<map>.wad.texturebackup`. Textures are stored at once,
even if you then undo or close without saving. **Save As** and **Save** keep them; **Save Into**
another WAD does not carry them over. Boom and vanilla formats are not supported for them.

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
