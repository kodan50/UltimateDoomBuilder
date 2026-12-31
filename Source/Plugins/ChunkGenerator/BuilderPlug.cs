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
		private ToolStripButton button;
		private ToolStripMenuItem menuitem;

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

			General.Interface.AddButton(button, ToolbarSection.Geometry);
			General.Interface.AddMenu(menuitem, MenuSection.EditGeometry);
		}

		private void InvokeTaggedAction(object sender, EventArgs e)
		{
			General.Interface.InvokeTaggedAction(sender, e);
		}

		public override void Dispose()
		{
			General.Actions.UnbindMethods(this);
			General.Interface.RemoveButton(button);
			General.Interface.RemoveMenu(menuitem);
			base.Dispose();
		}

		// Only the 2D editing modes can use this
		public override void OnEditEngage(Editing.EditMode oldmode, Editing.EditMode newmode)
		{
			base.OnEditEngage(oldmode, newmode);
			bool enabled = newmode is Editing.ClassicMode;
			button.Enabled = enabled;
			menuitem.Enabled = enabled;
		}

		public override void OnMapCloseBegin()
		{
			base.OnMapCloseBegin();
			button.Enabled = false;
			menuitem.Enabled = false;
		}

		[BeginAction("generatechunk")]
		public void GenerateChunk()
		{
			if(General.Map == null || !(General.Editing.Mode is Editing.ClassicMode)) return;

			List<Sector> selected = new List<Sector>(General.Map.Map.GetSelectedSectors(true));
			if(selected.Count == 0)
			{
				General.Interface.DisplayStatus(StatusType.Warning, "Select one or more sectors first (Sectors mode), then generate.");
				return;
			}

			try
			{
				List<SectorRegion> regions = new List<SectorRegion>();
				foreach(Sector s in selected) regions.Add(MapReader.Read(s));

				ChunkSettings settings = LoadSettings();
				settings.TextureExists = name => General.Map.Data.GetTextureExists(name) || General.Map.Data.GetFlatExists(name);
				string url = General.Settings.ReadPluginSetting("textureserver", "http://127.0.0.1:8197");

				using(GeneratorForm form = new GeneratorForm(regions, settings, url, TexturesUnavailable()))
				{
					form.GamePalette = GamePalette();
					DialogResult result = form.ShowDialog((Form)General.Interface);
					General.Settings.WritePluginSetting("textureserver", form.ServerUrl);
					if(result != DialogResult.OK) return;
					SaveSettings(form.Settings);
					if(!AddTextures(form.Textures.Values)) return;
					Apply(regions, form.Plans);
				}
			}
			catch(InvalidOperationException e)
			{
				General.ShowWarningMessage(e.Message, MessageBoxButtons.OK);
			}
		}

		// Custom textures are PNGs in a TX_ namespace, usable on floors only where textures and flats mix
		private static string TexturesUnavailable()
		{
			if(!General.Map.Config.MixTexturesFlats)
				return "Custom textures need a ZDoom-based game configuration (for example GZDoom: Doom 2). " +
					"Change it under File > Map Options, then try again.";
			if(string.IsNullOrEmpty(General.Map.FilePathName) || !File.Exists(General.Map.FilePathName))
				return "Save the map first. Custom textures are stored in a WAD next to it.";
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

		// Writes the chosen textures next to the map and makes sure the editor has loaded them
		private static bool AddTextures(ICollection<CustomTexture> textures)
		{
			if(textures.Count == 0) return true;

			string map = General.Map.FilePathName;
			string path = Path.Combine(Path.GetDirectoryName(map), Path.GetFileNameWithoutExtension(map) + "_textures.wad");
			try
			{
				Dictionary<string, byte[]> added = new Dictionary<string, byte[]>();
				foreach(CustomTexture t in textures) added[t.Name] = t.Png;
				TextureWad.Add(path, added);
			}
			catch(Exception e)
			{
				General.ShowErrorMessage("Could not save the textures, so nothing was changed.\n\n" + e.Message, MessageBoxButtons.OK);
				return false;
			}

			General.Map.Options.AddResource(new DataLocation(DataLocation.RESOURCE_WAD, path, false, false, false, null));
			General.Actions.InvokeAction("builder_reloadresources");

			foreach(CustomTexture t in textures)
			{
				if(General.Map.Data.GetTextureExists(t.Name)) continue;
				General.ShowErrorMessage("The textures were saved to " + path + " but the editor could not load them, so the chunk was not added.", MessageBoxButtons.OK);
				return false;
			}
			return true;
		}

		private void Apply(List<SectorRegion> regions, List<Plan> plans)
		{
			string overrun = MapWriter.CheckLimits(plans);
			if(overrun != null)
			{
				General.ShowWarningMessage("This chunk would give the map more " + overrun + " than its format allows. Use coarser detail or a smaller sector.", MessageBoxButtons.OK);
				return;
			}

			General.Map.UndoRedo.CreateUndo(regions.Count == 1 ? "Generate chunk" : "Generate " + regions.Count + " chunks");

			List<Sector> created = new List<Sector>();
			try
			{
				for(int i = 0; i < regions.Count; i++)
					created.AddRange(MapWriter.Apply(regions[i], plans[i]));
			}
			catch(Exception e)
			{
				General.Map.UndoRedo.WithdrawUndo();
				General.ErrorLogger.Add(ErrorType.Error, "Chunk Generator: " + e);
				General.ShowErrorMessage("Could not add the chunk to the map, so nothing was changed.\n\n" + e.Message, MessageBoxButtons.OK);
				return;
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
			General.Interface.DisplayStatus(StatusType.Action, "Generated " + created.Count + " new sectors.");
		}

		private static ChunkSettings LoadSettings()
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
			d.Doors = General.Settings.ReadPluginSetting("doors", d.Doors);
			d.Monsters = General.Settings.ReadPluginSetting("monsters", d.Monsters);
			d.MonsterTier = General.Settings.ReadPluginSetting("monstertier", d.MonsterTier);
			d.Items = General.Settings.ReadPluginSetting("items", d.Items);
			d.Decorations = General.Settings.ReadPluginSetting("decorations", d.Decorations);
			d.Clearance = General.Settings.ReadPluginSetting("clearance", d.Clearance);
			return d;
		}

		private static void SaveSettings(ChunkSettings s)
		{
			General.Settings.WritePluginSetting("style", (int)s.Style);
			General.Settings.WritePluginSetting("theme", s.Theme);
			General.Settings.WritePluginSetting("detail", s.Detail);
			General.Settings.WritePluginSetting("heightvariation", s.HeightVariation);
			General.Settings.WritePluginSetting("liquid", s.Liquid);
			General.Settings.WritePluginSetting("density", s.Density);
			General.Settings.WritePluginSetting("opensky", s.OpenSky);
			General.Settings.WritePluginSetting("doors", s.Doors);
			General.Settings.WritePluginSetting("monsters", s.Monsters);
			General.Settings.WritePluginSetting("monstertier", s.MonsterTier);
			General.Settings.WritePluginSetting("items", s.Items);
			General.Settings.WritePluginSetting("decorations", s.Decorations);
			General.Settings.WritePluginSetting("clearance", s.Clearance);
		}
	}
}
