using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>Options on the left, a live preview on the right.</summary>
	internal class GeneratorForm : Form
	{
		private readonly List<SectorRegion> regions;
		private readonly ChunkSettings settings;

		private readonly PictureBox preview = new PictureBox();
		private readonly Label status = new Label();
		private readonly Button accept = new Button();
		private readonly ComboBox style = new ComboBox(), theme = new ComboBox(), detail = new ComboBox();
		private readonly ComboBox water = new ComboBox();
		private readonly NumericUpDown seed = new NumericUpDown(), clearance = new NumericUpDown(), tier = new NumericUpDown();
		private readonly TrackBar density, height, liquid, monsters, items, decorations;
		private readonly CheckBox sky = new CheckBox(), doors = new CheckBox();
		private readonly CheckBox retexture = new CheckBox(), ribs = new CheckBox(), border = new CheckBox(), ceilings = new CheckBox(), pillars = new CheckBox();
		private readonly bool overhaul;
		private readonly Dictionary<string, Image> tiles = new Dictionary<string, Image>();
		private readonly Label densitylabel, heightlabel, liquidlabel;
		private readonly Timer delay = new Timer();
		private readonly TableLayoutPanel options = new TableLayoutPanel();

		private readonly Button custom = new Button();
		private readonly string texturesunavailable; // why custom textures cannot be used, or null

		/// <summary>Textures chosen in this dialog, to be added to the map's resources on OK.</summary>
		public Dictionary<TextureSlot, CustomTexture> Textures { get; private set; }
		public string ServerUrl { get; private set; }
		public string ImageFolder { get; set; }
		public Color[] GamePalette { get; set; }
		public Func<CustomTexture, bool> AddToMap { get; set; }

		/// <summary>One plan for each region, valid after the dialog returns OK.</summary>
		public List<Plan> Plans { get; private set; }
		public ChunkSettings Settings { get { return settings; } }

		public GeneratorForm(List<SectorRegion> regions, ChunkSettings settings, string serverurl, string texturesunavailable, bool overhaul)
		{
			this.overhaul = overhaul;
			this.texturesunavailable = texturesunavailable;
			ServerUrl = serverurl;
			Textures = new Dictionary<TextureSlot, CustomTexture>();
			this.regions = regions;
			this.settings = settings;

			Text = overhaul ? "Overhaul Sectors" : "Generate Chunk";
			AutoScaleMode = AutoScaleMode.Font;
			ClientSize = new Size(940, 640);
			MinimumSize = new Size(760, 640);
			StartPosition = FormStartPosition.CenterParent;
			ShowInTaskbar = false;
			MinimizeBox = false;
			KeyPreview = true;

			options.Dock = DockStyle.Left;
			options.Width = 300;
			options.Padding = new Padding(8);
			options.ColumnCount = 2;
			options.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
			options.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
			options.AutoScroll = true;

			if(!overhaul) AddCombo("Style", style, new[] { "Cave", "Terrain", "Rooms", "Pool room", "Storage", "Labyrinth" }, (int)settings.Style);
			AddCombo("Theme", theme, Theme.Names, Math.Max(0, Array.IndexOf(Theme.Names, settings.Theme)));
			custom.Text = "Custom textures...";
			custom.AutoSize = true;
			custom.Click += Custom_Click;
			AddRow("Textures", custom);
			if(!overhaul) AddCombo("Detail", detail, new[] { "Coarse", "Normal", "Fine" }, settings.Detail);

			FlowLayoutPanel seedpanel = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0), WrapContents = false };
			SetupNumber(seed, 0, 999999, settings.Seed);
			seed.Width = 90;
			Button reroll = new Button { Text = "New seed", AutoSize = true };
			reroll.Click += (s, e) => seed.Value = new Random().Next(1000000);
			seedpanel.Controls.Add(seed);
			seedpanel.Controls.Add(reroll);
			AddRow("Seed", seedpanel);

			densitylabel = AddSlider(overhaul ? "Detail amount" : "Rock", out density, settings.Density);
			heightlabel = AddSlider("Height changes", out height, settings.HeightVariation);
			liquidlabel = AddSlider("Liquid", out liquid, settings.Liquid);

			if(overhaul)
			{
				AddCheck(retexture, "Replace textures with the theme's", settings.Retexture);
				AddCheck(ribs, "Ribs along walls", settings.Ribs);
				AddCheck(border, "Floor borders", settings.Border);
				AddCheck(ceilings, "Ceiling detail and lights", settings.CeilingDetail);
				AddCheck(pillars, "Pillars in large spaces", settings.Pillars);
			}
			else
			{
				AddCombo("Water", water, new[] { "Dry", "Wading", "Underwater" }, settings.Water);
				AddCheck(sky, "Open sky", settings.OpenSky);
				AddCheck(doors, "Working doors", settings.Doors);
			}

			SetupNumber(clearance, 48, 512, settings.Clearance);
			clearance.Increment = 16;
			AddRow("Doorway space", clearance);

			AddSlider("Monsters", out monsters, settings.Monsters);
			SetupNumber(tier, 1, 9, settings.MonsterTier);
			AddRow("Toughest (1-9)", tier);
			AddSlider("Items", out items, settings.Items);
			AddSlider("Decorations", out decorations, settings.Decorations);
			// An empty last row takes up any spare height, so the rows above stay aligned
			Panel filler = new Panel { Height = 1, Margin = new Padding(0) };
			options.Controls.Add(filler);
			options.SetColumnSpan(filler, 2);

			FlowLayoutPanel buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 40, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(4) };
			Button cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 90, Height = 28 };
			accept.Text = overhaul ? "Overhaul" : "Generate";
			accept.Width = 90;
			accept.Height = 28;
			accept.Click += Accept_Click;
			buttons.Controls.Add(cancel);
			buttons.Controls.Add(accept);

			status.Dock = DockStyle.Bottom;
			status.Height = 44;
			status.Padding = new Padding(6, 4, 6, 0);

			preview.Dock = DockStyle.Fill;
			preview.BackColor = Color.FromArgb(24, 24, 28);

			Panel right = new Panel { Dock = DockStyle.Fill };
			right.Controls.Add(preview);
			right.Controls.Add(status);

			Controls.Add(right);
			Controls.Add(options);
			Controls.Add(buttons);

			AcceptButton = accept;
			CancelButton = cancel;

			// Wait for a pause in the changes before generating again
			delay.Interval = 200;
			delay.Tick += (s, e) => Regenerate();
			preview.Resize += (s, e) => Redraw();
			Shown += (s, e) => Regenerate();
			FormClosed += (s, e) => delay.Dispose();

			UpdateEnabled();
		}

		private void AddRow(string text, Control control)
		{
			Label label = new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 3, 3) };
			options.Controls.Add(label);
			options.Controls.Add(control);
		}

		private void AddCombo(string text, ComboBox box, string[] values, int selected)
		{
			box.DropDownStyle = ComboBoxStyle.DropDownList;
			box.Items.AddRange(values);
			box.SelectedIndex = selected;
			box.Width = 160;
			box.SelectedIndexChanged += (s, e) => { UpdateEnabled(); Changed(); };
			AddRow(text, box);
		}

		private void SetupNumber(NumericUpDown box, int min, int max, int value)
		{
			box.Minimum = min;
			box.Maximum = max;
			box.Value = Math.Max(min, Math.Min(max, value));
			box.Width = 80;
			box.ValueChanged += (s, e) => Changed();
		}

		private Label AddSlider(string text, out TrackBar bar, int value)
		{
			TrackBar slider = new TrackBar { Minimum = 0, Maximum = 100, TickFrequency = 25, SmallChange = 5, LargeChange = 20, Width = 170, AutoSize = false, Height = 32 };
			slider.Value = Math.Max(0, Math.Min(100, value));
			slider.ValueChanged += (s, e) => Changed();
			Label label = new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left };
			options.Controls.Add(label);
			options.Controls.Add(slider);
			bar = slider;
			return label;
		}

		private void AddCheck(CheckBox box, string text, bool value)
		{
			box.Text = text;
			box.Checked = value;
			box.AutoSize = true;
			box.CheckedChanged += (s, e) => Changed();
			options.Controls.Add(box);
			options.SetColumnSpan(box, 2);
		}

		private void UpdateEnabled()
		{
			if(overhaul) return;
			bool rooms = style.SelectedIndex == (int)ChunkStyle.Rooms;
			bool pool = style.SelectedIndex == (int)ChunkStyle.Pool;
			bool storage = style.SelectedIndex == (int)ChunkStyle.Storage;
			bool maze = style.SelectedIndex == (int)ChunkStyle.Labyrinth;
			water.Enabled = !pool;
			doors.Enabled = rooms;
			sky.Enabled = !storage; // crates stand in the room as it is
			theme.Enabled = !pool; // a pool room has its own materials
			densitylabel.Text = maze ? "Dead ends" : storage ? "Crate piles" : pool ? "Pillars" : (rooms ? "Room count" : (style.SelectedIndex == (int)ChunkStyle.Terrain ? "Outcrops" : "Rock"));
			if(heightlabel != null) heightlabel.Text = storage ? "Stack height" : pool ? "Pool depth" : "Height changes";
			if(liquidlabel != null) liquidlabel.Text = maze ? "Tall chambers" : storage ? "Loose crates" : pool ? "Pool size" : "Liquid";
		}

		private void Custom_Click(object sender, EventArgs e)
		{
			if(texturesunavailable != null)
			{
				MessageBox.Show(this, texturesunavailable, "Custom textures", MessageBoxButtons.OK, MessageBoxIcon.Information);
				return;
			}

			bool pool = !overhaul && style.SelectedIndex == (int)ChunkStyle.Pool;
			using(TextureWorkshop form = new TextureWorkshop(pool ? "Pool" : Theme.Names[theme.SelectedIndex], ServerUrl, Textures, GamePalette, AddToMap))
			{
				form.ImageFolder = ImageFolder;
				DialogResult result = form.ShowDialog(this);
				ServerUrl = form.ServerUrl;
				ImageFolder = form.ImageFolder;
				if(result != DialogResult.OK) return;
				Textures = form.Chosen;
			}

			custom.Text = Textures.Count == 0 ? "Custom textures..." : "Custom textures (" + Textures.Count + ")...";
			Regenerate();
		}

		private void Changed()
		{
			delay.Stop();
			delay.Start();
		}

		private void ReadControls()
		{
			if(overhaul)
			{
				settings.Retexture = retexture.Checked;
				settings.Ribs = ribs.Checked;
				settings.Border = border.Checked;
				settings.CeilingDetail = ceilings.Checked;
				settings.Pillars = pillars.Checked;
			}
			else
			{
				settings.Style = (ChunkStyle)style.SelectedIndex;
				settings.Detail = detail.SelectedIndex;
				settings.OpenSky = sky.Checked;
				settings.Water = Math.Max(0, water.SelectedIndex);
				settings.Doors = doors.Checked;
			}
			settings.Theme = Theme.Names[theme.SelectedIndex];
			settings.Seed = (int)seed.Value;
			settings.Density = density.Value;
			settings.HeightVariation = height.Value;
			settings.Liquid = liquid.Value;
			settings.Clearance = (int)clearance.Value;
			settings.Monsters = monsters.Value;
			settings.MonsterTier = (int)tier.Value;
			settings.Items = items.Value;
			settings.Decorations = decorations.Value;

			settings.CustomTextures = new Dictionary<TextureSlot, string>();
			foreach(KeyValuePair<TextureSlot, CustomTexture> t in Textures) settings.CustomTextures[t.Key] = t.Value.Name;
		}

		private void Regenerate()
		{
			delay.Stop();
			ReadControls();

			Cursor previous = Cursor.Current;
			Cursor.Current = Cursors.WaitCursor;
			try
			{
				List<Plan> plans = new List<Plan>();
				int sectors = 0, lines = 0, things = 0;
				List<string> warnings = new List<string>();
				List<RegionInput> all = new List<RegionInput>();
				foreach(SectorRegion r in regions) all.Add(r.Input);
				TextureSwaps swaps = overhaul ? Overhaul.Swaps(all, settings) : null;
				for(int i = 0; i < regions.Count; i++)
				{
					ChunkSettings s = settings.Clone();
					s.Seed += i * 101; // so that two equal sectors do not come out the same
					Plan plan = overhaul ? Overhaul.Generate(regions[i].Input, s, swaps) : Generator.Generate(regions[i].Input, s);
					plans.Add(plan);
					sectors += plan.Sectors.Count - 1;
					lines += plan.Lines.Count;
					things += plan.Things.Count;
					foreach(string w in plan.Warnings)
						if(!warnings.Contains(w)) warnings.Add(w);
				}

				Plans = plans;
				accept.Enabled = true;
				status.Text = sectors + " new sectors, " + lines + " lines, " + things + " things. " +
					"Green: halls, orange: doors, blue: windows.\n" + string.Join(" ", warnings.ToArray());
			}
			catch(Exception e)
			{
				Plans = null;
				accept.Enabled = false;
				status.Text = e.Message;
				General.ErrorLogger.Add(ErrorType.Warning, "Chunk Generator: " + e);
			}
			finally
			{
				Cursor.Current = previous;
			}

			Redraw();
		}

		private void Redraw()
		{
			if(preview.Width < 32 || preview.Height < 32) return;

			List<RegionInput> inputs = new List<RegionInput>();
			List<Plan> plans = new List<Plan>();
			for(int i = 0; i < regions.Count; i++)
			{
				inputs.Add(regions[i].Input);
				plans.Add(Plans != null ? Plans[i] : null);
			}

			Image old = preview.Image;
			Dictionary<string, Image> pictures = new Dictionary<string, Image>();
			if(texturesunavailable == null)
				foreach(string name in TileTextures.Names)
				{
					if(!tiles.ContainsKey(name)) tiles[name] = TileTextures.Draw(name);
					pictures[name] = tiles[name];
				}
			foreach(CustomTexture t in Textures.Values) pictures[t.Name] = t.Picture;
			preview.Image = PreviewRenderer.Render(inputs, plans, preview.Width, preview.Height, pictures);
			if(old != null) old.Dispose();
		}

		private void Accept_Click(object sender, EventArgs e)
		{
			// Apply any change still waiting, so what is built matches the settings shown
			if(delay.Enabled) Regenerate();
			if(Plans == null) return;
			DialogResult = DialogResult.OK;
			Close();
		}
	}
}
