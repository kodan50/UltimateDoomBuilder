using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>A generated picture that has been chosen for one of the theme's surfaces.</summary>
	internal class CustomTexture
	{
		public string Name;
		public byte[] Png;
		public Bitmap Picture;
	}

	/// <summary>Proposes textures for each surface of a chunk and lets one be picked per surface.</summary>
	internal class TextureForm : Form
	{
		private const int TextureSize = 128;
		private const int Options = 4;

		private static readonly string[] SlotNames = { "Walls and cliffs", "Floor / ground", "Second floor", "Steps and trim" };

		// Wording matters: naming a material gives a surface, naming a subject gives a picture of things
		private const string Frame = "seamless texture, close-up of a surface, flat even lighting, no objects, no characters, no text, ";

		private readonly Dictionary<TextureSlot, CustomTexture> chosen;
		private readonly string[] prompts = new string[4];
		private readonly List<CustomTexture>[] proposals = new List<CustomTexture>[4];
		private readonly Color[] palette;

		private readonly TextBox server = new TextBox(), prompt = new TextBox();
		private readonly Label status = new Label();
		private readonly ListBox slots = new ListBox();
		private readonly PictureBox[] thumbs = new PictureBox[Options];
		private readonly Button generate = new Button(), clear = new Button(), accept = new Button();
		private readonly CheckBox match = new CheckBox();
		private readonly BackgroundWorker worker = new BackgroundWorker();

		public Dictionary<TextureSlot, CustomTexture> Chosen { get { return chosen; } }
		public string ServerUrl { get { return server.Text.Trim(); } }

		private class Job
		{
			public int Slot, Seed;
			public string Url, Prompt;
			public bool Match;
		}

		public TextureForm(string themename, string url, Dictionary<TextureSlot, CustomTexture> current, Color[] palette)
		{
			chosen = new Dictionary<TextureSlot, CustomTexture>(current);
			this.palette = palette;
			string[] defaults = DefaultPrompts(themename);
			for(int i = 0; i < 4; i++)
			{
				prompts[i] = defaults[i];
				proposals[i] = new List<CustomTexture>();
				CustomTexture t;
				if(chosen.TryGetValue((TextureSlot)i, out t)) proposals[i].Add(t);
			}

			Text = "Custom Textures";
			AutoScaleMode = AutoScaleMode.Font;
			ClientSize = new Size(760, 500);
			FormBorderStyle = FormBorderStyle.FixedDialog;
			StartPosition = FormStartPosition.CenterParent;
			MinimizeBox = false;
			MaximizeBox = false;
			ShowInTaskbar = false;

			Controls.Add(new Label { Text = "Image server", Location = new Point(12, 15), AutoSize = true });
			server.SetBounds(100, 12, 220, 23);
			server.Text = url;
			Controls.Add(server);

			slots.SetBounds(12, 46, 160, 90);
			slots.Items.AddRange(SlotNames);
			Controls.Add(slots);

			Controls.Add(new Label { Text = "Describe the material", Location = new Point(184, 46), AutoSize = true });
			prompt.SetBounds(184, 66, 564, 70);
			prompt.Multiline = true;
			prompt.TextChanged += (s, e) => { if(slots.SelectedIndex >= 0) prompts[slots.SelectedIndex] = prompt.Text; };
			Controls.Add(prompt);

			generate.SetBounds(12, 148, 160, 28);
			generate.Text = "Generate " + Options + " options";
			generate.Click += Generate_Click;
			Controls.Add(generate);

			match.SetBounds(184, 150, 200, 24);
			match.Text = "Limit to the game's colors";
			match.Checked = false;
			match.Enabled = palette != null;
			Controls.Add(match);

			clear.SetBounds(588, 148, 160, 28);
			clear.Text = "Keep theme's texture";
			clear.Click += (s, e) => { chosen.Remove((TextureSlot)slots.SelectedIndex); ShowSlot(); };
			Controls.Add(clear);

			// Each option is shown two by two, so that seams would show
			for(int i = 0; i < Options; i++)
			{
				int index = i;
				thumbs[i] = new PictureBox { BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand, Padding = new Padding(3) };
				thumbs[i].SetBounds(12 + i * 186, 190, 178, 178);
				thumbs[i].SizeMode = PictureBoxSizeMode.Zoom;
				thumbs[i].Click += (s, e) => Choose(index);
				Controls.Add(thumbs[i]);
			}

			status.SetBounds(12, 380, 736, 70);
			Controls.Add(status);

			accept.SetBounds(556, 460, 90, 28);
			accept.Text = "Use these";
			accept.DialogResult = DialogResult.OK;
			Controls.Add(accept);
			Button cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
			cancel.SetBounds(658, 460, 90, 28);
			Controls.Add(cancel);
			CancelButton = cancel;

			worker.WorkerReportsProgress = true;
			worker.WorkerSupportsCancellation = true;
			worker.DoWork += Work;
			worker.ProgressChanged += Progress;
			worker.RunWorkerCompleted += Completed;
			FormClosing += (s, e) => worker.CancelAsync();

			slots.SelectedIndexChanged += (s, e) => ShowSlot();
			slots.SelectedIndex = 0;
			status.Text = "Pick a surface, generate, then click the option you like. Surfaces you leave alone keep the theme's texture.";
		}

		private static string[] DefaultPrompts(string theme)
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
					return new[] { "dark red flesh and bone wall", "cracked black rock with glowing red veins", "rusty iron grating stained red", "tarnished brass with rivets" };
				case "Urban":
					return new[] { "old red brick wall", "cracked asphalt", "worn wooden floor planks", "grey concrete ledge" };
				default:
					return new[] { "grey metal tech wall panels with rivets", "dark metal floor plates", "green circuit board floor panels", "yellow and black hazard striped metal" };
			}
		}

		private void ShowSlot()
		{
			int slot = slots.SelectedIndex;
			if(slot < 0) return;
			prompt.Text = prompts[slot];

			CustomTexture pick;
			chosen.TryGetValue((TextureSlot)slot, out pick);
			clear.Enabled = pick != null;
			for(int i = 0; i < Options; i++)
			{
				Image old = thumbs[i].Image;
				CustomTexture t = i < proposals[slot].Count ? proposals[slot][i] : null;
				thumbs[i].Image = t != null ? Tiled(t.Picture) : null;
				thumbs[i].BackColor = t != null && pick != null && t.Name == pick.Name ? Color.Orange : SystemColors.Control;
				if(old != null) old.Dispose();
			}
		}

		private static Bitmap Tiled(Bitmap texture)
		{
			Bitmap result = new Bitmap(texture.Width * 2, texture.Height * 2);
			using(Graphics g = Graphics.FromImage(result))
				for(int x = 0; x < 2; x++)
					for(int y = 0; y < 2; y++)
						g.DrawImage(texture, x * texture.Width, y * texture.Height, texture.Width, texture.Height);
			return result;
		}

		private void Choose(int index)
		{
			int slot = slots.SelectedIndex;
			if(slot < 0 || index >= proposals[slot].Count) return;
			chosen[(TextureSlot)slot] = proposals[slot][index];
			ShowSlot();
		}

		private void Generate_Click(object sender, EventArgs e)
		{
			if(worker.IsBusy || slots.SelectedIndex < 0 || prompt.Text.Trim().Length == 0) return;
			int slot = slots.SelectedIndex;

			// Keep the chosen option in view while new ones arrive
			proposals[slot].Clear();
			ShowSlot();

			generate.Enabled = false;
			accept.Enabled = false;
			status.Text = "Generating. The first picture can take a few minutes while the model loads.";
			worker.RunWorkerAsync(new Job { Slot = slot, Url = ServerUrl, Prompt = Frame + prompt.Text.Trim(), Match = match.Checked, Seed = new Random().Next(1000000) });
		}

		// Runs away from the window so that it stays usable
		private void Work(object sender, DoWorkEventArgs e)
		{
			Job job = (Job)e.Argument;
			TextureClient client = new TextureClient(job.Url);
			string model = client.ModelName();
			for(int i = 0; i < Options && !worker.CancellationPending; i++)
			{
				byte[] raw = client.Generate(job.Prompt, 512, 8, job.Seed + i);
				if(worker.CancellationPending) break;
				worker.ReportProgress(i + 1, new object[] { job.Slot, Shrink(raw, job.Match ? palette : null), model });
			}
		}

		private void Progress(object sender, ProgressChangedEventArgs e)
		{
			if(IsDisposed) return;
			object[] result = (object[])e.UserState;
			proposals[(int)result[0]].Add((CustomTexture)result[1]);
			status.Text = e.ProgressPercentage + " of " + Options + " from " + result[2] + ". Click an option to use it.";
			ShowSlot();
		}

		private void Completed(object sender, RunWorkerCompletedEventArgs e)
		{
			if(IsDisposed) return;
			generate.Enabled = true;
			accept.Enabled = true;
			if(e.Error != null)
				status.Text = "No picture from " + ServerUrl + ": " + e.Error.Message +
					"\nStart a server with start-texture-server.cmd (see the plugin's README) or correct the address.";
		}

		// Scales down to a Doom-sized texture and optionally reduces to the game's colors
		private static CustomTexture Shrink(byte[] raw, Color[] colors)
		{
			Bitmap small = new Bitmap(TextureSize, TextureSize, PixelFormat.Format32bppArgb);
			using(Bitmap source = new Bitmap(new MemoryStream(raw)))
			using(Graphics g = Graphics.FromImage(small))
			using(ImageAttributes wrap = new ImageAttributes())
			{
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				wrap.SetWrapMode(WrapMode.Tile); // sample across the edges, or the scaling itself makes a seam
				g.DrawImage(source, new Rectangle(0, 0, TextureSize, TextureSize), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, wrap);
			}

			if(colors != null)
			{
				for(int y = 0; y < TextureSize; y++)
					for(int x = 0; x < TextureSize; x++)
						small.SetPixel(x, y, Nearest(small.GetPixel(x, y), colors));
			}

			MemoryStream png = new MemoryStream();
			small.Save(png, ImageFormat.Png);
			byte[] bytes = png.ToArray();
			return new CustomTexture { Name = TextureWad.NameFor(bytes), Png = bytes, Picture = small };
		}

		private static Color Nearest(Color c, Color[] colors)
		{
			Color best = colors[0];
			int distance = int.MaxValue;
			foreach(Color p in colors)
			{
				int r = c.R - p.R, g = c.G - p.G, b = c.B - p.B;
				int d = 3 * r * r + 4 * g * g + 2 * b * b;
				if(d < distance) { distance = d; best = p; }
			}
			return best;
		}
	}
}
