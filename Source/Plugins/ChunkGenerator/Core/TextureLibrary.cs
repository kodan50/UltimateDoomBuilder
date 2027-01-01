using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>A texture made or imported by the user.</summary>
	public class CustomTexture
	{
		public string Name;
		public byte[] Png;
		public Bitmap Picture;
		public byte[] Source;   // the full size picture it was made from, which variations start from
		public string Prompt = "";
	}

	/// <summary>
	/// The textures the user has made, kept in a folder: NAME.png is the texture, NAME.source the
	/// full size picture and NAME.txt its description.
	/// </summary>
	public class TextureLibrary
	{
		public const int Size = 128;
		private readonly string folder;

		public TextureLibrary(string folder)
		{
			this.folder = folder;
			Directory.CreateDirectory(folder);
		}

		public static string DefaultFolder
		{
			get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"ChunkGenerator\textures"); }
		}

		public string Folder { get { return folder; } }

		/// <summary>Everything kept, newest first. Files that cannot be read are skipped.</summary>
		public List<CustomTexture> All()
		{
			List<FileInfo> files = new List<FileInfo>(new DirectoryInfo(folder).GetFiles("*.png"));
			files.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));

			List<CustomTexture> result = new List<CustomTexture>();
			foreach(FileInfo file in files)
			{
				string name = Path.GetFileNameWithoutExtension(file.Name).ToUpperInvariant();
				if(name.Length > 8) continue;
				try
				{
					byte[] png = File.ReadAllBytes(file.FullName);
					string source = Path.Combine(folder, name + ".source"), prompt = Path.Combine(folder, name + ".txt");
					result.Add(new CustomTexture
					{
						Name = name, Png = png, Picture = Load(png),
						Source = File.Exists(source) ? File.ReadAllBytes(source) : png,
						Prompt = File.Exists(prompt) ? File.ReadAllText(prompt, Encoding.UTF8) : ""
					});
				}
				catch(Exception) { }
			}
			return result;
		}

		public void Save(CustomTexture texture)
		{
			File.WriteAllBytes(Path.Combine(folder, texture.Name + ".png"), texture.Png);
			if(texture.Source != null) File.WriteAllBytes(Path.Combine(folder, texture.Name + ".source"), texture.Source);
			File.WriteAllText(Path.Combine(folder, texture.Name + ".txt"), texture.Prompt ?? "", Encoding.UTF8);
		}

		public void Delete(string name)
		{
			foreach(string extension in new[] { ".png", ".source", ".txt" })
				File.Delete(Path.Combine(folder, name + extension));
		}

		// A bitmap that does not keep its file or stream open
		private static Bitmap Load(byte[] bytes)
		{
			using(MemoryStream stream = new MemoryStream(bytes))
			using(Bitmap image = new Bitmap(stream))
				return new Bitmap(image);
		}

		/// <summary>Scales a picture down to a Doom-sized texture, optionally in the game's colors.</summary>
		public static CustomTexture Make(byte[] raw, string prompt, Color[] colors)
		{
			Bitmap small = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
			using(Bitmap source = Load(raw))
			using(Graphics g = Graphics.FromImage(small))
			using(ImageAttributes wrap = new ImageAttributes())
			{
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				wrap.SetWrapMode(WrapMode.Tile); // sample across the edges, or the scaling itself makes a seam
				g.DrawImage(source, new Rectangle(0, 0, Size, Size), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, wrap);
			}
			if(colors != null) Reduce(small, colors);
			return Finish(small, raw, prompt);
		}

		/// <summary>
		/// A recolored copy, which needs no image model. Brightness runs from -100 to 100 and hue
		/// is a turn of the color wheel in degrees.
		/// </summary>
		public static CustomTexture Adjust(CustomTexture texture, int brightness, int hue)
		{
			using(Bitmap source = Load(texture.Source ?? texture.Png))
			{
				// Rotation of the colors about the grey axis
				double angle = hue * Math.PI / 180, cos = Math.Cos(angle), sin = Math.Sin(angle);
				float same = (float)(cos + (1 - cos) / 3), next = (float)((1 - cos) / 3 + sin / Math.Sqrt(3)), last = (float)((1 - cos) / 3 - sin / Math.Sqrt(3));
				float light = brightness / 200f;
				ColorMatrix matrix = new ColorMatrix(new[]
				{
					new float[] { same, next, last, 0, 0 },
					new float[] { last, same, next, 0, 0 },
					new float[] { next, last, same, 0, 0 },
					new float[] { 0, 0, 0, 1, 0 },
					new float[] { light, light, light, 0, 1 }
				});

				using(Bitmap changed = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb))
				{
					using(Graphics g = Graphics.FromImage(changed))
					using(ImageAttributes attributes = new ImageAttributes())
					{
						attributes.SetColorMatrix(matrix);
						g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
					}
					MemoryStream stream = new MemoryStream();
					changed.Save(stream, ImageFormat.Png);
					return Make(stream.ToArray(), texture.Prompt, null);
				}
			}
		}

		private static CustomTexture Finish(Bitmap small, byte[] raw, string prompt)
		{
			MemoryStream png = new MemoryStream();
			small.Save(png, ImageFormat.Png);
			byte[] bytes = png.ToArray();
			return new CustomTexture { Name = TextureWad.NameFor(bytes), Png = bytes, Picture = small, Source = raw, Prompt = prompt };
		}

		private static void Reduce(Bitmap image, Color[] colors)
		{
			for(int y = 0; y < image.Height; y++)
			{
				for(int x = 0; x < image.Width; x++)
				{
					Color c = image.GetPixel(x, y), best = colors[0];
					int distance = int.MaxValue;
					foreach(Color p in colors)
					{
						int r = c.R - p.R, g = c.G - p.G, b = c.B - p.B;
						int d = 3 * r * r + 4 * g * g + 2 * b * b;
						if(d < distance) { distance = d; best = p; }
					}
					image.SetPixel(x, y, best);
				}
			}
		}

		/// <summary>The texture two by two, so that seams would show.</summary>
		public static Bitmap Tiled(Bitmap texture)
		{
			Bitmap result = new Bitmap(texture.Width * 2, texture.Height * 2);
			using(Graphics g = Graphics.FromImage(result))
				for(int x = 0; x < 2; x++)
					for(int y = 0; y < 2; y++)
						g.DrawImage(texture, x * texture.Width, y * texture.Height, texture.Width, texture.Height);
			return result;
		}
	}
}
