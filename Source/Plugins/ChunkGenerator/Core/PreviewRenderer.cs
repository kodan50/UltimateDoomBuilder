using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>Draws a top-down picture of a plan: floor height as brightness, liquids in colour.</summary>
	public static class PreviewRenderer
	{
		public static Bitmap Render(RegionInput input, Plan plan, int width, int height)
		{
			return Render(new[] { input }, new[] { plan }, width, height);
		}

		/// <summary>Draws several regions and their plans in one picture. A null plan draws the outline only.</summary>
		public static Bitmap Render(IList<RegionInput> inputs, IList<Plan> plans, int width, int height, IDictionary<string, Image> textures = null)
		{
			Bitmap image = new Bitmap(Math.Max(1, width), Math.Max(1, height));
			using(Graphics g = Graphics.FromImage(image))
			{
				g.Clear(Color.FromArgb(24, 24, 28));

				double minx = double.MaxValue, miny = double.MaxValue, maxx = double.MinValue, maxy = double.MinValue;
				foreach(RegionInput input in inputs)
				{
					foreach(RegionEdge e in input.Edges)
					{
						minx = Math.Min(minx, e.A.X); maxx = Math.Max(maxx, e.A.X);
						miny = Math.Min(miny, e.A.Y); maxy = Math.Max(maxy, e.A.Y);
					}
				}
				if(minx > maxx) return image;
				double scale = Math.Min((width - 16) / Math.Max(1, maxx - minx), (height - 16) / Math.Max(1, maxy - miny));
				double offx = (width - (maxx - minx) * scale) / 2, offy = (height - (maxy - miny) * scale) / 2;
				Func<Pt, PointF> map = p => new PointF((float)(offx + (p.X - minx) * scale), (float)(height - offy - (p.Y - miny) * scale));

				for(int i = 0; i < inputs.Count; i++)
					Draw(g, inputs[i], plans[i], map, scale, textures);
			}
			return image;
		}

		private static void Draw(Graphics g, RegionInput input, Plan plan, Func<Pt, PointF> map, double scale, IDictionary<string, Image> textures)
		{
			if(plan != null)
			{
				int low = int.MaxValue, high = int.MinValue;
				foreach(SectorSpec s in plan.Sectors)
				{
					if(s.IsDoor) continue;
					low = Math.Min(low, s.Floor); high = Math.Max(high, s.Floor);
				}

				g.SmoothingMode = SmoothingMode.None;
				List<Brush> brushes = new List<Brush>();
				foreach(SectorSpec s in plan.Sectors) brushes.Add(FloorBrush(s, low, high, textures, map, scale));
				foreach(Face f in plan.Faces)
					g.FillPolygon(brushes[f.Sector], new[] { map(f.A), map(f.B), map(f.C) });
				foreach(Brush b in brushes) b.Dispose();

				g.SmoothingMode = SmoothingMode.AntiAlias;
				using(Pen wall = new Pen(Color.White, 1.4f))
				using(Pen step = new Pen(Color.FromArgb(150, 20, 20, 20), 1f))
				using(Pen door = new Pen(Color.Orange, 2f))
				{
					foreach(PlanLine l in plan.Lines)
					{
						if(l.SourceId >= 0) continue;
						Pen pen = l.DoorUse ? door : (l.Back == Plan.NoSector ? wall : step);
						g.DrawLine(pen, map(plan.Vertices[l.V1]), map(plan.Vertices[l.V2]));
					}
				}

				foreach(PlanThing t in plan.Things)
				{
					Color c = t.IsMonster ? Color.Red : (t.Type == 2035 || t.Radius == 16 && !IsPickup(t.Type) ? Color.Khaki : Color.DeepSkyBlue);
					float r = (float)Math.Max(2, t.Radius * scale);
					PointF p = map(t.Position);
					using(Brush b = new SolidBrush(c)) g.FillEllipse(b, p.X - r, p.Y - r, r * 2, r * 2);
				}
			}

			g.SmoothingMode = SmoothingMode.AntiAlias;
			foreach(RegionEdge e in input.Edges)
			{
				Color c = e.Kind == EdgeKind.Wall ? Color.White :
					(e.Kind == EdgeKind.Passage ? Color.Lime : (e.Kind == EdgeKind.Door ? Color.Orange : Color.Cyan));
				using(Pen pen = new Pen(c, 2.5f)) g.DrawLine(pen, map(e.A), map(e.B));
			}
		}

		// Floors with a supplied picture are drawn with it, one texel to a map unit
		private static Brush FloorBrush(SectorSpec s, int low, int high, IDictionary<string, Image> textures, Func<Pt, PointF> map, double scale)
		{
			Image picture;
			if(s.Water && s.AirPocket) return new SolidBrush(Color.FromArgb(170, 225, 235));
			if(s.Water) return new SolidBrush(Color.FromArgb(40, 90, Math.Max(90, Math.Min(230, 200 + (s.Floor - s.WaterSurface)))));
			if(textures == null || s.IsDoor || !textures.TryGetValue(s.FloorTexture, out picture))
				return new SolidBrush(SectorColor(s, low, high));

			TextureBrush brush = new TextureBrush(picture);
			PointF origin = map(new Pt(0, 0));
			brush.TranslateTransform(origin.X, origin.Y);
			brush.ScaleTransform((float)scale, (float)scale);
			return brush;
		}

		private static bool IsPickup(int type)
		{
			return type >= 2001 && type <= 2049 || type == 82;
		}

		private static Color SectorColor(SectorSpec s, int low, int high)
		{
			if(s.IsDoor) return Color.FromArgb(180, 120, 40);
			if(s.NoThings) return Color.FromArgb(Math.Min(230, 120 + (s.Floor - low) / 2), Math.Min(180, 85 + (s.Floor - low) / 3), 50);
			int shade = 70 + (high > low ? (s.Floor - low) * 110 / (high - low) : 55);
			shade = Math.Max(40, Math.Min(220, shade));
			switch(s.FloorTexture)
			{
				case "NUKAGE1":
				case "SLIME01": return Color.FromArgb(40, 150, 40);
				case "FWATER1": return Color.FromArgb(40, 80, 180);
				case "LAVA1":
				case "RROCK05": return Color.FromArgb(220, 100, 20);
				case "BLOOD1": return Color.FromArgb(150, 20, 20);
				case "GRASS1":
				case "GRASS2": return Color.FromArgb(shade / 2, shade * 3 / 4, shade / 3);
			}
			if(s.CeilingTexture != null && (s.CeilingTexture.StartsWith("TLITE") || s.CeilingTexture.StartsWith("CEIL3_4")))
				return Color.FromArgb(shade, shade, shade / 2);
			return Color.FromArgb(shade * 9 / 10, shade * 4 / 5, shade * 2 / 3);
		}
	}
}
