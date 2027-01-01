using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>One window for making, looking through, changing and using custom textures.</summary>
	internal class TextureWorkshop : Form
	{
		// Wording matters: naming a material gives a surface, naming a subject gives a picture of things
		private const string Frame = "seamless texture, close-up of a surface, flat even lighting, no objects, no characters, no text, ";
		private static readonly string[] SlotNames = { "Walls", "Floor", "Second floor", "Steps" };

		private readonly TextureLibrary library = new TextureLibrary(TextureLibrary.DefaultFolder);
		private readonly Dictionary<string, CustomTexture> textures = new Dictionary<string, CustomTexture>();
		private readonly Dictionary<TextureSlot, CustomTexture> chosen;
		private readonly Color[] palette;
		private readonly Func<CustomTexture, bool> addtomap;

		private readonly ListView gallery = new ListView();
		private readonly ImageList thumbs = new ImageList();
		private readonly PictureBox large = new PictureBox();
		private readonly TextBox server = new TextBox(), prompt = new TextBox();
		private readonly ComboBox ideas = new ComboBox();
		private readonly NumericUpDown count = new NumericUpDown();
		private readonly TrackBar strength = new TrackBar(), brightness = new TrackBar(), hue = new TrackBar();
		private readonly CheckBox match = new CheckBox();
		private readonly Button generate = new Button(), vary = new Button(), stop = new Button(), recolor = new Button();
		private readonly Button delete = new Button(), export = new Button(), tomap = new Button();
		private readonly Button[] slots = new Button[4];
		private readonly Label status = new Label(), assigned = new Label(), name = new Label();
		private readonly BackgroundWorker worker = new BackgroundWorker();

		/// <summary>Textures picked for the theme's surfaces.</summary>
		public Dictionary<TextureSlot, CustomTexture> Chosen { get { return chosen; } }
		public string ServerUrl { get { return server.Text.Trim(); } }
		/// <summary>Where the image program and model are, when GenerativeWorkbench cannot start them itself.</summary>
		public string ImageFolder { get; set; }

		private class Job
		{
			public int Count, Seed;
			public string Url, Folder, Prompt;
			public byte[] From;     // null to make new pictures
			public double Strength;
			public Color[] Colors;
		}

		/// <param name="current">Surfaces already picked, or null when the window is opened on its own.</param>
		/// <param name="addtomap">Stores a texture in the map, or null where that is not possible.</param>
		public TextureWorkshop(string themename, string url, Dictionary<TextureSlot, CustomTexture> current, Color[] palette, Func<CustomTexture, bool> addtomap)
		{
			chosen = current == null ? null : new Dictionary<TextureSlot, CustomTexture>(current);
			this.palette = palette;
			this.addtomap = addtomap;

			Text = "Texture Workshop";
			AutoScaleMode = AutoScaleMode.Font;
			ClientSize = new Size(1040, 680);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			StartPosition = FormStartPosition.CenterParent;
			MinimizeBox = false;
			MaximizeBox = false;
			ShowInTaskbar = false;

			// Left: making pictures
			Caption(12, 12, "What should it look like?");
			ideas.SetBounds(12, 32, 280, 23);
			ideas.DropDownStyle = ComboBoxStyle.DropDownList;
			ideas.Items.AddRange(Ideas(themename));
			ideas.SelectedIndexChanged += (s, e) => prompt.Text = (string)ideas.SelectedItem;
			Controls.Add(ideas);
			prompt.SetBounds(12, 60, 280, 90);
			prompt.Multiline = true;
			Controls.Add(prompt);

			Caption(12, 163, "How many");
			count.SetBounds(90, 160, 60, 23);
			count.Minimum = 1;
			count.Maximum = 12;
			count.Value = 4;
			Controls.Add(count);
			match.SetBounds(164, 160, 130, 23);
			match.Text = "Game colors only";
			match.Enabled = palette != null;
			Controls.Add(match);

			Place(generate, 12, 192, 280, "Generate new textures", (s, e) => Start(false));

			Caption(12, 238, "Variations of the selected one:   close ... far");
			Slider(strength, 12, 258, 30, 90, 60);
			Place(vary, 12, 306, 196, "Make variations", (s, e) => Start(true));
			Place(stop, 216, 306, 76, "Stop", (s, e) => worker.CancelAsync());

			Caption(12, 356, "Recolor (no image model needed):");
			Caption(12, 378, "Brightness");
			Slider(brightness, 90, 374, -100, 100, 0);
			Caption(12, 422, "Color");
			Slider(hue, 90, 418, -180, 180, 0);
			Place(recolor, 12, 466, 280, "Save a recolored copy", Recolor_Click);

			Caption(12, 512, "Image server");
			server.SetBounds(12, 532, 190, 23);
			server.Text = url;
			Controls.Add(server);
			Place(new Button(), 208, 530, 84, "Folder...", Folder_Click);

			// Middle: the selected texture, two by two
			large.SetBounds(306, 12, 384, 384);
			large.SizeMode = PictureBoxSizeMode.Zoom;
			large.BorderStyle = BorderStyle.FixedSingle;
			large.Paint += Preview_Paint;
			Controls.Add(large);
			name.SetBounds(306, 402, 384, 20);
			Controls.Add(name);

			if(chosen != null)
			{
				Caption(306, 428, "Use the selected texture for:");
				for(int i = 0; i < 4; i++)
				{
					TextureSlot slot = (TextureSlot)i;
					slots[i] = new Button();
					Place(slots[i], 306 + i * 97, 448, 93, SlotNames[i], (s, e) => Assign(slot));
				}
				assigned.SetBounds(306, 484, 384, 44);
				Controls.Add(assigned);
			}

			Place(tomap, 306, 534, 126, "Add to map", (s, e) => AddToMap());
			Place(export, 436, 534, 126, "Export PNG...", Export_Click);
			Place(delete, 566, 534, 124, "Delete", Delete_Click);
			Place(new Button(), 306, 570, 126, "Import picture...", Import_Click);

			// Right: everything kept
			Caption(706, 12, "Your textures");
			thumbs.ImageSize = new Size(88, 88);
			thumbs.ColorDepth = ColorDepth.Depth32Bit;
			gallery.SetBounds(706, 32, 322, 574);
			gallery.View = View.LargeIcon;
			gallery.LargeImageList = thumbs;
			gallery.MultiSelect = false;
			gallery.HideSelection = false;
			gallery.SelectedIndexChanged += (s, e) => ShowSelected();
			Controls.Add(gallery);

			status.SetBounds(12, 614, 780, 56);
			Controls.Add(status);

			Button close = new Button { Text = chosen == null ? "Close" : "Cancel", DialogResult = DialogResult.Cancel };
			close.SetBounds(930, 638, 98, 30);
			Controls.Add(close);
			CancelButton = close;
			if(chosen != null)
			{
				Button use = new Button { Text = "Use these", DialogResult = DialogResult.OK };
				use.SetBounds(826, 638, 98, 30);
				Controls.Add(use);
			}

			worker.WorkerReportsProgress = true;
			worker.WorkerSupportsCancellation = true;
			worker.DoWork += Work;
			worker.ProgressChanged += Progress;
			worker.RunWorkerCompleted += Completed;
			FormClosing += (s, e) => worker.CancelAsync();

			foreach(CustomTexture t in library.All()) Keep(t, false);
			ideas.SelectedIndex = 0;
			if(gallery.Items.Count > 0) gallery.Items[0].Selected = true;
			status.Text = "Everything you generate or import is kept in " + library.Folder + ".";
			ShowSelected();
		}

		private static string[] Ideas(string theme)
		{
			switch(theme)
			{
				case "Alien jungle":
					return new[] { "mossy ancient stone blocks with thin glowing turquoise circuit lines", "dark soil covered in teal and purple moss",
						"cracked brown flagstones with moss in the joints", "carved stone band with glowing turquoise inlay" };
				case "Alien desert":
					return new[] { "weathered sandstone brickwork with faint engraved symbols", "rippled orange desert sand with small pebbles",
						"worn ochre stone paving slabs", "polished bronze band with geometric engraving" };
				case "Alien neon":
					return new[] { "dark metal panels with glowing magenta light strips", "purple crystalline floor tiles with glowing seams",
						"teal polished alien metal plating", "black metal with a bright cyan light strip" };
				case "Hell":
					return new[] { "jagged blood red rock face", "cracked black stone floor with glowing red veins", "dark red flesh and bone", "black iron band with a glowing red slit" };
				case "Pool":
					return new[] { "small pale aqua ceramic mosaic tiles with white grout", "small deep blue glazed mosaic tiles", "small white square ceramic tiles", "mint green glass mosaic tiles" };
				case "Urban":
					return new[] { "old red brick wall", "cracked asphalt", "worn wooden floor planks", "grey concrete ledge" };
				default:
					return new[] { "grey metal tech wall panels with rivets", "dark metal floor plates", "green circuit board floor panels", "yellow and black hazard striped metal" };
			}
		}

		private void Caption(int x, int y, string text)
		{
			Controls.Add(new Label { Text = text, Location = new Point(x, y), AutoSize = true });
		}

		private void Place(Button button, int x, int y, int width, string text, EventHandler click)
		{
			button.SetBounds(x, y, width, 30);
			button.Text = text;
			button.Click += click;
			Controls.Add(button);
		}

		private void Slider(TrackBar bar, int x, int y, int min, int max, int value)
		{
			bar.AutoSize = false;
			bar.SetBounds(x, y, x < 50 ? 280 : 202, 36);
			bar.Minimum = min;
			bar.Maximum = max;
			bar.Value = value;
			bar.TickFrequency = (max - min) / 4;
			Controls.Add(bar);
		}

		private CustomTexture Selected
		{
			get { return gallery.SelectedItems.Count == 0 ? null : textures[gallery.SelectedItems[0].Name]; }
		}

		// Puts a texture in the gallery; new ones go first and become the selection
		private void Keep(CustomTexture texture, bool isnew)
		{
			if(isnew) library.Save(texture);
			if(textures.ContainsKey(texture.Name)) return;

			textures[texture.Name] = texture;
			thumbs.Images.Add(texture.Name, texture.Picture);
			ListViewItem item = new ListViewItem(texture.Name) { Name = texture.Name, ImageKey = texture.Name, ToolTipText = texture.Prompt };
			if(isnew) gallery.Items.Insert(0, item);
			else gallery.Items.Add(item);

			// The list does not reorder itself when an item is put in front
			if(isnew)
			{
				gallery.BeginUpdate();
				gallery.View = View.SmallIcon;
				gallery.View = View.LargeIcon;
				gallery.EndUpdate();
			}
		}

		private void Choose(string texturename)
		{
			ListViewItem item = gallery.Items[texturename];
			if(item == null) return;
			item.Selected = true;
			item.EnsureVisible();
		}

		private void ShowSelected()
		{
			CustomTexture t = Selected;
			large.Tag = t;
			name.Text = t == null ? "Nothing selected." : t.Name + "   (shown two by two)";
			if(t != null && t.Prompt.Length > 0) prompt.Text = t.Prompt;
			brightness.Value = 0;
			hue.Value = 0;
			large.Invalidate();
			UpdateButtons();
		}

		private void Preview_Paint(object sender, PaintEventArgs e)
		{
			CustomTexture t = large.Tag as CustomTexture;
			if(t == null) return;
			e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
			using(Bitmap tiled = TextureLibrary.Tiled(t.Picture))
				e.Graphics.DrawImage(tiled, large.ClientRectangle);
		}

		private void UpdateButtons()
		{
			bool one = Selected != null, idle = !worker.IsBusy;
			generate.Enabled = idle;
			vary.Enabled = idle && one;
			stop.Enabled = !idle;
			recolor.Enabled = delete.Enabled = export.Enabled = one;
			tomap.Enabled = one && addtomap != null;
			if(chosen == null) return;

			List<string> used = new List<string>();
			for(int i = 0; i < 4; i++)
			{
				slots[i].Enabled = one;
				CustomTexture t;
				if(chosen.TryGetValue((TextureSlot)i, out t)) used.Add(SlotNames[i] + ": " + t.Name);
			}
			assigned.Text = used.Count == 0 ? "No surfaces picked: the theme's own textures are used." :
				string.Join("   ", used.ToArray()) + "\nPress a surface again to give it back to the theme.";
		}

		private void Assign(TextureSlot slot)
		{
			CustomTexture t = Selected, already;
			if(t == null) return;
			if(chosen.TryGetValue(slot, out already) && already.Name == t.Name) chosen.Remove(slot);
			else chosen[slot] = t;
			UpdateButtons();
		}

		private void Start(bool variations)
		{
			CustomTexture from = Selected;
			if(worker.IsBusy || prompt.Text.Trim().Length == 0 || (variations && from == null)) return;

			status.Text = "Looking for an image model. The first picture can take a few minutes while it loads.";
			worker.RunWorkerAsync(new Job
			{
				Count = (int)count.Value, Seed = new Random().Next(1000000), Url = ServerUrl, Folder = ImageFolder,
				Prompt = prompt.Text.Trim(), From = variations ? from.Source : null, Strength = strength.Value / 100.0,
				Colors = match.Checked ? palette : null
			});
			UpdateButtons();
		}

		// Runs away from the window so that it stays usable
		private void Work(object sender, DoWorkEventArgs e)
		{
			Job job = (Job)e.Argument;
			string url = TextureServer.Ensure(job.Url, job.Folder, text => worker.ReportProgress(0, text));
			worker.ReportProgress(0, new Uri(url));
			TextureClient client = new TextureClient(url);
			for(int i = 0; i < job.Count && !worker.CancellationPending; i++)
			{
				byte[] raw = job.From == null ?
					client.Generate(Frame + job.Prompt, 512, 8, job.Seed + i) :
					client.Refine(job.From, Frame + job.Prompt, job.Strength, 512, 8, job.Seed + i);
				worker.ReportProgress(i + 1, TextureLibrary.Make(raw, job.Prompt, job.Colors));
			}
		}

		private void Progress(object sender, ProgressChangedEventArgs e)
		{
			if(IsDisposed) return;
			if(e.UserState is string) { status.Text = (string)e.UserState; return; }
			if(e.UserState is Uri) { server.Text = e.UserState.ToString().TrimEnd('/'); status.Text = "Generating..."; return; }

			CustomTexture texture = (CustomTexture)e.UserState;
			string before = prompt.Text;
			try
			{
				Keep(texture, true);
				status.Text = e.ProgressPercentage + " ready. Click one to see it large.";
				// Follow the first new one, but leave alone a selection made while the rest arrive
				if(e.ProgressPercentage == 1) Choose(texture.Name);
				prompt.Text = before;
			}
			catch(Exception error)
			{
				status.Text = "Could not keep a texture: " + error.Message;
			}
		}

		private void Completed(object sender, RunWorkerCompletedEventArgs e)
		{
			if(IsDisposed) return;
			UpdateButtons();
			if(e.Error != null)
				status.Text = "No pictures: " + e.Error.Message +
					"\nThe theme's Doom textures will be used. To make your own, press Folder... or correct the server address.";
		}

		private void Recolor_Click(object sender, EventArgs e)
		{
			CustomTexture t = Selected;
			if(t == null) return;
			if(brightness.Value == 0 && hue.Value == 0) { status.Text = "Move the Brightness or Color slider first."; return; }
			CustomTexture copy = TextureLibrary.Adjust(t, brightness.Value, hue.Value);
			Keep(copy, true);
			Choose(copy.Name);
		}

		private void AddToMap()
		{
			CustomTexture t = Selected;
			if(t == null || addtomap == null) return;
			if(addtomap(t)) status.Text = t.Name + " is now in the map's WAD, and in the editor's texture browser.";
		}

		private void Delete_Click(object sender, EventArgs e)
		{
			CustomTexture t = Selected;
			if(t == null) return;
			if(MessageBox.Show(this, "Delete " + t.Name + " from your textures? Maps that already use it keep their own copy.",
				"Texture Workshop", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

			library.Delete(t.Name);
			textures.Remove(t.Name);
			gallery.Items.RemoveByKey(t.Name);
			thumbs.Images.RemoveByKey(t.Name);
			if(chosen != null)
				foreach(TextureSlot slot in new List<TextureSlot>(chosen.Keys))
					if(chosen[slot].Name == t.Name) chosen.Remove(slot);
			ShowSelected();
		}

		private void Export_Click(object sender, EventArgs e)
		{
			CustomTexture t = Selected;
			if(t == null) return;
			using(SaveFileDialog dialog = new SaveFileDialog { Filter = "PNG picture|*.png", FileName = t.Name + ".png" })
			{
				if(dialog.ShowDialog(this) != DialogResult.OK) return;
				File.WriteAllBytes(dialog.FileName, t.Png);
			}
		}

		private void Import_Click(object sender, EventArgs e)
		{
			using(OpenFileDialog dialog = new OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp", Multiselect = true })
			{
				if(dialog.ShowDialog(this) != DialogResult.OK) return;
				foreach(string file in dialog.FileNames)
				{
					try
					{
						CustomTexture t = TextureLibrary.Make(File.ReadAllBytes(file), "", match.Checked ? palette : null);
						Keep(t, true);
						Choose(t.Name);
					}
					catch(Exception error)
					{
						status.Text = "Could not import " + Path.GetFileName(file) + ": " + error.Message;
					}
				}
			}
		}

		private void Folder_Click(object sender, EventArgs e)
		{
			using(FolderBrowserDialog dialog = new FolderBrowserDialog { Description = "Choose GenerativeWorkbench's ImageGen folder (with the Z-Image Turbo model in it)." })
			{
				if(dialog.ShowDialog(this) != DialogResult.OK) return;
				if(!TextureServer.IsImageFolder(dialog.SelectedPath))
				{
					status.Text = "That folder does not hold both the image program and the Z-Image Turbo model.";
					return;
				}
				ImageFolder = dialog.SelectedPath;
				status.Text = "Folder set. Press Generate.";
			}
		}
	}
}
