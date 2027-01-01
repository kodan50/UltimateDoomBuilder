using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// Mosaic tile textures drawn by code: original artwork, seamless by construction, and
	/// available without an image server.
	/// </summary>
	public static class TileTextures
	{
		public const string Aqua = "POOLAQUA", Deep = "POOLDEEP", Navy = "POOLNAVY", White = "POOLWHIT", Mint = "POOLMINT", Light = "POOLLITE";
		private const int Size = 64, Tile = 8;

		public static readonly string[] Names = { Aqua, Deep, Navy, White, Mint, Light };

		public static bool Has(string name) { return Array.IndexOf(Names, name) >= 0; }

		private static Color[] Shades(string name)
		{
			switch(name)
			{
				case Aqua: return new[] { Rgb(150, 214, 226), Rgb(178, 228, 233), Rgb(120, 180, 214), Rgb(214, 240, 240), Rgb(134, 198, 220) };
				case Deep: return new[] { Rgb(44, 92, 142), Rgb(32, 66, 116), Rgb(72, 128, 166), Rgb(140, 170, 186), Rgb(38, 78, 104) };
				case Navy: return new[] { Rgb(14, 24, 52), Rgb(10, 18, 42), Rgb(20, 34, 66), Rgb(12, 22, 48) };
				case White: return new[] { Rgb(226, 229, 228), Rgb(218, 222, 222), Rgb(233, 235, 233) };
				case Mint: return new[] { Rgb(150, 224, 192), Rgb(184, 236, 208), Rgb(108, 200, 178), Rgb(222, 244, 228) };
				default: return new[] { Rgb(255, 253, 232), Rgb(255, 250, 222) };
			}
		}

		private static Color Rgb(int r, int g, int b) { return Color.FromArgb(r, g, b); }

		private static Color Shade(Color c, int amount)
		{
			return Color.FromArgb(Clamp(c.R + amount), Clamp(c.G + amount), Clamp(c.B + amount));
		}

		private static int Clamp(int v) { return Math.Max(0, Math.Min(255, v)); }

		public static Bitmap Draw(string name)
		{
			Color[] shades = Shades(name);
			int seed = 17;
			foreach(char c in name) seed = seed * 31 + c;
			Rng rng = new Rng(seed);

			bool light = name == Light;
			Color grout = light ? Rgb(236, 232, 210) : (name == Navy ? Rgb(6, 10, 24) : (name == White ? Rgb(160, 166, 170) : Shade(shades[0], -45)));

			Bitmap image = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
			for(int ty = 0; ty < Size / Tile; ty++)
			{
				for(int tx = 0; tx < Size / Tile; tx++)
				{
					Color tile = rng.Pick(shades);
					for(int y = 0; y < Tile; y++)
					{
						for(int x = 0; x < Tile; x++)
						{
							Color c = tile;
							if(x == Tile - 1 || y == Tile - 1) c = grout;
							else if(!light)
							{
								if(x == 0 || y == 0) c = Shade(tile, 22);
								else if(x == Tile - 2 || y == Tile - 2) c = Shade(tile, -20);
								else c = Shade(tile, rng.Next(7) - 3);
							}
							image.SetPixel(tx * Tile + x, ty * Tile + y, c);
						}
					}
				}
			}
			return image;
		}

		public static byte[] Png(Bitmap image)
		{
			MemoryStream stream = new MemoryStream();
			image.Save(stream, ImageFormat.Png);
			return stream.ToArray();
		}
	}
}
