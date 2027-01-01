using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using CodeImp.DoomBuilder.Data;
using System.Windows.Forms;
using CodeImp.DoomBuilder.Actions;
using CodeImp.DoomBuilder.Map;
using CodeImp.DoomBuilder.Plugins;
using CodeImp.DoomBuilder.Windows;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	public class BuilderPlug : Plug
	{
		private ToolStripButton button, overhaulbutton;
		private ToolStripMenuItem menuitem, overhaulitem, workshopitem, expanditem;

		public override string Name { get { return "Chunk Generator"; } }

		public override void OnInitialize()
		{
			base.OnInitialize();
			General.Actions.BindMethods(this);

			Image icon;
			using(var stream = GetResourceStream("Chunk.png")) icon = new Bitmap(stream);

			button = new ToolStripButton("Generate Chunk in Selected Sectors", icon, InvokeTaggedAction)
			{
				DisplayStyle = ToolStripItemDisplayStyle.Image,
				Tag = "generatechunk",
				Enabled = false
			};
			menuitem = new ToolStripMenuItem("Generate Chunk in Selected Sectors...", icon, InvokeTaggedAction)
			{
				Tag = "generatechunk",
				Enabled = false
			};

			overhaulbutton = new ToolStripButton("Overhaul Selected Sectors", icon, InvokeTaggedAction)
			{
				DisplayStyle = ToolStripItemDisplayStyle.Image,
				Tag = "overhaulsectors",
				Enabled = false
			};
			overhaulitem = new ToolStripMenuItem("Overhaul Selected Sectors...", icon, InvokeTaggedAction)
			{
				Tag = "overhaulsectors",
				Enabled = false
			};

			General.Interface.AddButton(button, ToolbarSection.Geometry);
			General.Interface.AddMenu(menuitem, MenuSection.EditGeometry);
			General.Interface.AddButton(overhaulbutton, ToolbarSection.Geometry);
			General.Interface.AddMenu(overhaulitem, MenuSection.EditGeometry);

			workshopitem = new ToolStripMenuItem("Texture Workshop...", icon, InvokeTaggedAction)
			{
				Tag = "textureworkshop",
				Enabled = false
			};
			General.Interface.AddMenu(workshopitem, MenuSection.EditGeometry);

			expanditem = new ToolStripMenuItem("Generate Area Beyond Line...", icon, InvokeTaggedAction)
			{
				Tag = "generatebeyond",
				Enabled = false
			};
			General.Interface.AddMenu(expanditem, MenuSection.EditGeometry);
		}

		private void InvokeTaggedAction(object sender, EventArgs e)
		{
			General.Interface.InvokeTaggedAction(sender, e);
		}

		public override void Dispose()
		{
			TextureServer.Stop(); // only stops a server this plugin started
			General.Actions.UnbindMethods(this);
			General.Interface.RemoveButton(button);
			General.Interface.RemoveMenu(menuitem);
			General.Interface.RemoveButton(overhaulbutton);
			General.Interface.RemoveMenu(overhaulitem);
			General.Interface.RemoveMenu(workshopitem);
			General.Interface.RemoveMenu(expanditem);
			base.Dispose();
		}

		// Only the 2D editing modes can use this
		public override void OnEditEngage(Editing.EditMode oldmode, Editing.EditMode newmode)
		{
			base.OnEditEngage(oldmode, newmode);
			bool enabled = newmode is Editing.ClassicMode;
			button.Enabled = overhaulbutton.Enabled = workshopitem.Enabled = expanditem.Enabled = enabled;
			menuitem.Enabled = overhaulitem.Enabled = enabled;
		}

		public override void OnMapCloseBegin()
		{
			base.OnMapCloseBegin();
			button.Enabled = overhaulbutton.Enabled = workshopitem.Enabled = expanditem.Enabled = false;
			menuitem.Enabled = overhaulitem.Enabled = false;
		}

		[BeginAction("generatechunk")]
		public void GenerateChunk()
		{
			Run(false);
		}

		[BeginAction("overhaulsectors")]
		public void OverhaulSectors()
		{
			Run(true);
		}

		[BeginAction("textureworkshop")]
		public void OpenWorkshop()
		{
			if(General.Map == null) return;

			string url = General.Settings.ReadPluginSetting("textureserver", "http://127.0.0.1:8197");
			string unavailable = TexturesUnavailable();
			Func<CustomTexture, bool> add = null;
			if(unavailable == null) add = AddToMap;

			using(TextureWorkshop form = new TextureWorkshop(General.Settings.ReadPluginSetting("theme", "Tech"), url, null, GamePalette(), add))
			{
				form.ImageFolder = General.Settings.ReadPluginSetting("imagefolder", "");
				form.ShowDialog((Form)General.Interface);
				General.Settings.WritePluginSetting("textureserver", form.ServerUrl);
				General.Settings.WritePluginSetting("imagefolder", form.ImageFolder ?? "");
			}
		}

		private static bool AddToMap(CustomTexture texture)
		{
			return AddTextures(new[] { texture });
		}

		[BeginAction("generatebeyond")]
		public void GenerateBeyond()
		{
			if(General.Map == null || !(General.Editing.Mode is Editing.ClassicMode)) return;

			List<Linedef> selected = new List<Linedef>(General.Map.Map.GetSelectedLinedefs(true));
			if(selected.Count != 1)
			{
				General.Interface.DisplayStatus(StatusType.Warning, "Select one line first (Linedefs mode): a door, or a wall to break through.");
				return;
			}

			bool changed = false;
			try
			{
				ExpandBuilder builder = new ExpandBuilder(selected[0]);

				ExpansionSettings shape = new ExpansionSettings
				{
					Width = General.Settings.ReadPluginSetting("expand.width", 2048),
					Depth = General.Settings.ReadPluginSetting("expand.depth", 2048),
					Irregularity = General.Settings.ReadPluginSetting("expand.irregularity", 50),
					Seed = new Random().Next(1000000)
				};
				bool door = General.Settings.ReadPluginSetting("expand.door", true);
				int height = General.Settings.ReadPluginSetting("expand.height", 192);
				using(ExpandForm first = new ExpandForm(shape, height, door, builder.HasDoor))
				{
					if(first.ShowDialog((Form)General.Interface) != DialogResult.OK) return;
					shape = first.Shape;
					height = first.RoomHeight;
					door = first.AddDoor;
				}
				General.Settings.WritePluginSetting("expand.width", shape.Width);
				General.Settings.WritePluginSetting("expand.depth", shape.Depth);
				General.Settings.WritePluginSetting("expand.irregularity", shape.Irregularity);
				General.Settings.WritePluginSetting("expand.height", height);
				if(!builder.HasDoor) General.Settings.WritePluginSetting("expand.door", door);

				// The empty area is drawn first, so that the generator can work on it like any sector.
				// Cancelling takes it away again.
				General.Map.UndoRedo.CreateUndo("Generate area beyond line");
				changed = true;
				Sector area = builder.Draw(shape, height, door);
				General.Map.Map.Update();

				SectorRegion region = MapReader.Read(area);
				if(ShowGenerator(new List<SectorRegion> { region }, false, true)) changed = false;
			}
			catch(InvalidOperationException e)
			{
				General.ShowWarningMessage(e.Message, MessageBoxButtons.OK);
			}
			finally
			{
				if(changed)
				{
					General.Map.UndoRedo.WithdrawUndo();
					General.Map.Map.Update();
					General.Interface.RedrawDisplay();
				}
			}
		}

		private void Run(bool overhaul)
		{
			if(General.Map == null || !(General.Editing.Mode is Editing.ClassicMode)) return;

			List<Sector> selected = new List<Sector>(General.Map.Map.GetSelectedSectors(true));
			if(selected.Count == 0)
			{
				General.Interface.DisplayStatus(StatusType.Warning, "Select one or more sectors first (Sectors mode).");
				return;
			}

			try
			{
				List<SectorRegion> regions = new List<SectorRegion>();
				foreach(Sector s in selected) regions.Add(MapReader.Read(s, overhaul));

				ShowGenerator(regions, overhaul, false);
			}
			catch(InvalidOperationException e)
			{
				General.ShowWarningMessage(e.Message, MessageBoxButtons.OK);
			}
		}

		// Shows the generator's window and applies what was chosen. True when the map got the result.
		// With beyond set, the caller has already started an undo step.
		private bool ShowGenerator(List<SectorRegion> regions, bool overhaul, bool beyond)
		{
			ChunkSettings settings = LoadSettings(overhaul);
			if(beyond) settings.Style = ChunkStyle.Rooms;
			string unavailable = TexturesUnavailable();
			// The tile textures can be added to the map, so they count as present where that works
			settings.TextureExists = name => (unavailable == null && TileTextures.Has(name)) ||
				General.Map.Data.GetTextureExists(name) || General.Map.Data.GetFlatExists(name);
			settings.SwimmableWater = General.Map.UDMF;
			string url = General.Settings.ReadPluginSetting("textureserver", "http://127.0.0.1:8197");

			using(GeneratorForm form = new GeneratorForm(regions, settings, url, unavailable, overhaul))
			{
				form.GamePalette = GamePalette();
				if(unavailable == null) form.AddToMap = AddToMap;
				form.ImageFolder = General.Settings.ReadPluginSetting("imagefolder", "");
				DialogResult result = form.ShowDialog((Form)General.Interface);
				General.Settings.WritePluginSetting("textureserver", form.ServerUrl);
				General.Settings.WritePluginSetting("imagefolder", form.ImageFolder ?? "");
				if(result != DialogResult.OK) return false;
				SaveSettings(form.Settings, overhaul);
				if(!AddTextures(WithTiles(form.Textures.Values, form.Plans))) return false;
				return Apply(regions, form.Plans, overhaul, beyond);
			}
		}

		// Custom textures are PNGs in a TX_ namespace, usable on floors only where textures and flats mix
		private static string TexturesUnavailable()
		{
			if(!General.Map.Config.MixTexturesFlats)
				return "Custom textures need a ZDoom-based game configuration (for example GZDoom: Doom 2). " +
					"Change it under File > Map Options, then try again.";
			if(string.IsNullOrEmpty(General.Map.FilePathName) || !File.Exists(General.Map.FilePathName))
				return "Save the map first. Custom textures are stored inside its WAD.";
			return null;
		}

		private static Color[] GamePalette()
		{
			Playpal playpal = General.Map.Data.Palette;
			if(playpal == null) return null;
			Color[] colors = new Color[256];
			for(int i = 0; i < 256; i++) colors[i] = Color.FromArgb(playpal[i].r, playpal[i].g, playpal[i].b);
			return colors;
		}

		// Adds whichever built-in tile textures the plans use
		private static ICollection<CustomTexture> WithTiles(ICollection<CustomTexture> chosen, List<Plan> plans)
		{
			HashSet<string> used = new HashSet<string>();
			foreach(Plan p in plans)
			{
				foreach(SectorSpec s in p.Sectors)
				{
					used.Add(s.FloorTexture); used.Add(s.CeilingTexture);
					used.Add(s.WallTexture); used.Add(s.LowerTexture); used.Add(s.UpperTexture);
				}
				if(p.Swaps != null)
					foreach(string wall in p.Swaps.Walls.Values) used.Add(wall);
			}

			List<CustomTexture> result = new List<CustomTexture>(chosen);
			if(TexturesUnavailable() != null) return result;
			foreach(string name in TileTextures.Names)
			{
				if(!used.Contains(name)) continue; // even if another file has it, this map should carry its own
				Bitmap picture = TileTextures.Draw(name);
				result.Add(new CustomTexture { Name = name, Png = TileTextures.Png(picture), Picture = picture });
			}
			return result;
		}

		// Stores the textures inside the map's own WAD, which the editor loads along with the map
		private static bool AddTextures(ICollection<CustomTexture> textures)
		{
			if(textures.Count == 0) return true;

			Dictionary<string, byte[]> added = new Dictionary<string, byte[]>();
			foreach(CustomTexture t in textures) added[t.Name] = t.Png;

			try
			{
				General.Map.ModifyMapFile(path => TextureWad.Embed(path, added));
			}
			catch(Exception e)
			{
				General.ShowErrorMessage("Could not store the textures in the map file, so the map was not changed.\n\n" + e.Message, MessageBoxButtons.OK);
				return false;
			}

			foreach(CustomTexture t in textures)
			{
				if(General.Map.Data.GetTextureExists(t.Name)) continue;
				General.ShowErrorMessage("The textures were stored in the map file but the editor could not load them, so nothing else was changed.", MessageBoxButtons.OK);
				return false;
			}
			return true;
		}

		private bool Apply(List<SectorRegion> regions, List<Plan> plans, bool overhaul, bool beyond)
		{
			string overrun = MapWriter.CheckLimits(plans);
			if(overrun != null)
			{
				General.ShowWarningMessage("This chunk would give the map more " + overrun + " than its format allows. Use coarser detail or a smaller sector.", MessageBoxButtons.OK);
				return false;
			}

			if(!beyond) General.Map.UndoRedo.CreateUndo(overhaul ? "Overhaul sectors" :
				(regions.Count == 1 ? "Generate chunk" : "Generate " + regions.Count + " chunks"));

			List<Sector> created = new List<Sector>();
			try
			{
				for(int i = 0; i < regions.Count; i++)
					created.AddRange(MapWriter.Apply(regions[i], plans[i]));
			}
			catch(Exception e)
			{
				if(!beyond) General.Map.UndoRedo.WithdrawUndo(); // otherwise the caller does
				General.ErrorLogger.Add(ErrorType.Error, "Chunk Generator: " + e);
				General.ShowErrorMessage("Could not add the chunk to the map, so nothing was changed.\n\n" + e.Message, MessageBoxButtons.OK);
				return false;
			}

			General.Map.Map.Update();
			General.Map.ThingsFilter.Update();
			General.Map.Data.UpdateUsedTextures();
			General.Map.IsChanged = true;

			// The selection is stale after splitting lines
			General.Map.Map.ClearAllSelected();
			if(General.Editing.Mode is Editing.ClassicMode)
			{
				// Re-entering the mode rebuilds its labels and highlight
				General.Editing.Mode.OnUndoEnd();
			}
			General.Interface.RedrawDisplay();
			General.Interface.DisplayStatus(StatusType.Action, (overhaul ? "Overhauled " + regions.Count + " sectors, adding " : "Generated ") + created.Count + " new sectors.");
			return true;
		}

		private static ChunkSettings LoadSettings(bool overhaul)
		{
			ChunkSettings d = new ChunkSettings();
			d.Style = (ChunkStyle)General.Settings.ReadPluginSetting("style", (int)d.Style);
			d.Theme = General.Settings.ReadPluginSetting("theme", d.Theme);
			d.Detail = General.Settings.ReadPluginSetting("detail", d.Detail);
			d.Seed = new Random().Next(1000000);
			d.HeightVariation = General.Settings.ReadPluginSetting("heightvariation", d.HeightVariation);
			d.Liquid = General.Settings.ReadPluginSetting("liquid", d.Liquid);
			d.Density = General.Settings.ReadPluginSetting("density", d.Density);
			d.OpenSky = General.Settings.ReadPluginSetting("opensky", d.OpenSky);
			d.Water = General.Settings.ReadPluginSetting("water", d.Water);
			d.Doors = General.Settings.ReadPluginSetting("doors", d.Doors);
			d.Monsters = General.Settings.ReadPluginSetting("monsters", d.Monsters);
			d.MonsterTier = General.Settings.ReadPluginSetting("monstertier", d.MonsterTier);
			d.Items = General.Settings.ReadPluginSetting("items", d.Items);
			d.Decorations = General.Settings.ReadPluginSetting("decorations", d.Decorations);
			d.Clearance = General.Settings.ReadPluginSetting("clearance", d.Clearance);
			if(overhaul)
			{
				// Rooms that already exist usually have their monsters and items
				d.Theme = General.Settings.ReadPluginSetting("overhaul.theme", d.Theme);
				d.Water = 0;
				d.Density = General.Settings.ReadPluginSetting("overhaul.amount", 60);
				d.HeightVariation = General.Settings.ReadPluginSetting("overhaul.height", 50);
				d.Liquid = General.Settings.ReadPluginSetting("overhaul.liquid", 30);
				d.Clearance = General.Settings.ReadPluginSetting("overhaul.clearance", 64);
				d.Monsters = General.Settings.ReadPluginSetting("overhaul.monsters", 0);
				d.Items = General.Settings.ReadPluginSetting("overhaul.items", 0);
				d.Decorations = General.Settings.ReadPluginSetting("overhaul.decorations", 30);
				d.Retexture = General.Settings.ReadPluginSetting("overhaul.retexture", true);
				d.Ribs = General.Settings.ReadPluginSetting("overhaul.ribs", true);
				d.Border = General.Settings.ReadPluginSetting("overhaul.border", true);
				d.CeilingDetail = General.Settings.ReadPluginSetting("overhaul.ceiling", true);
				d.Pillars = General.Settings.ReadPluginSetting("overhaul.pillars", true);
			}
			if(d.Theme == "Nether") d.Theme = "Hell"; // the two were merged
			return d;
		}

		private static void SaveSettings(ChunkSettings s, bool overhaul)
		{
			if(overhaul)
			{
				General.Settings.WritePluginSetting("overhaul.theme", s.Theme);
				General.Settings.WritePluginSetting("overhaul.amount", s.Density);
				General.Settings.WritePluginSetting("overhaul.height", s.HeightVariation);
				General.Settings.WritePluginSetting("overhaul.liquid", s.Liquid);
				General.Settings.WritePluginSetting("overhaul.clearance", s.Clearance);
				General.Settings.WritePluginSetting("overhaul.monsters", s.Monsters);
				General.Settings.WritePluginSetting("overhaul.items", s.Items);
				General.Settings.WritePluginSetting("overhaul.decorations", s.Decorations);
				General.Settings.WritePluginSetting("overhaul.retexture", s.Retexture);
				General.Settings.WritePluginSetting("overhaul.ribs", s.Ribs);
				General.Settings.WritePluginSetting("overhaul.border", s.Border);
				General.Settings.WritePluginSetting("overhaul.ceiling", s.CeilingDetail);
				General.Settings.WritePluginSetting("overhaul.pillars", s.Pillars);
				General.Settings.WritePluginSetting("monstertier", s.MonsterTier);
				return;
			}

			General.Settings.WritePluginSetting("style", (int)s.Style);
			General.Settings.WritePluginSetting("theme", s.Theme);
			General.Settings.WritePluginSetting("detail", s.Detail);
			General.Settings.WritePluginSetting("heightvariation", s.HeightVariation);
			General.Settings.WritePluginSetting("liquid", s.Liquid);
			General.Settings.WritePluginSetting("density", s.Density);
			General.Settings.WritePluginSetting("opensky", s.OpenSky);
			General.Settings.WritePluginSetting("water", s.Water);
			General.Settings.WritePluginSetting("doors", s.Doors);
			General.Settings.WritePluginSetting("monsters", s.Monsters);
			General.Settings.WritePluginSetting("monstertier", s.MonsterTier);
			General.Settings.WritePluginSetting("items", s.Items);
			General.Settings.WritePluginSetting("decorations", s.Decorations);
			General.Settings.WritePluginSetting("clearance", s.Clearance);
		}
	}
}
