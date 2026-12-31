using System;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	public struct Pt
	{
		public double X, Y;

		public Pt(double x, double y) { X = x; Y = y; }

		public static Pt operator +(Pt a, Pt b) { return new Pt(a.X + b.X, a.Y + b.Y); }
		public static Pt operator -(Pt a, Pt b) { return new Pt(a.X - b.X, a.Y - b.Y); }
		public static Pt operator *(Pt a, double s) { return new Pt(a.X * s, a.Y * s); }

		public double Length { get { return Math.Sqrt(X * X + Y * Y); } }
		public static double Distance(Pt a, Pt b) { return (a - b).Length; }

		/// <summary>Positive when c lies to the left of the line a-b.</summary>
		public static double Orient(Pt a, Pt b, Pt c)
		{
			return (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
		}

		public static double SegmentDistance(Pt p, Pt a, Pt b)
		{
			Pt d = b - a;
			double len = d.X * d.X + d.Y * d.Y;
			if(len <= 0) return Distance(p, a);
			double t = ((p.X - a.X) * d.X + (p.Y - a.Y) * d.Y) / len;
			t = Math.Max(0, Math.Min(1, t));
			return Distance(p, a + d * t);
		}

		/// <summary>True when the open segments a-b and c-d cross at a single interior point.</summary>
		public static bool SegmentsCross(Pt a, Pt b, Pt c, Pt d)
		{
			double o1 = Orient(a, b, c), o2 = Orient(a, b, d);
			double o3 = Orient(c, d, a), o4 = Orient(c, d, b);
			return ((o1 > 0 && o2 < 0) || (o1 < 0 && o2 > 0)) && ((o3 > 0 && o4 < 0) || (o3 < 0 && o4 > 0));
		}

		public override string ToString() { return "(" + X + ", " + Y + ")"; }
	}

	/// <summary>Deterministic random numbers, so a seed always produces the same chunk.</summary>
	public class Rng
	{
		private ulong state;

		public Rng(int seed)
		{
			state = (ulong)(uint)seed * 0x9E3779B97F4A7C15UL + 0x2545F4914F6CDD1DUL;
		}

		private ulong NextRaw()
		{
			state += 0x9E3779B97F4A7C15UL;
			ulong z = state;
			z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
			z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
			return z ^ (z >> 31);
		}

		public double NextDouble() { return (NextRaw() >> 11) * (1.0 / (1UL << 53)); }

		/// <summary>Integer in [0, max).</summary>
		public int Next(int max) { return max <= 1 ? 0 : (int)(NextRaw() % (ulong)max); }

		/// <summary>Integer in [min, max] inclusive.</summary>
		public int Range(int min, int max) { return min + Next(max - min + 1); }

		public bool Chance(double percent) { return NextDouble() * 100.0 < percent; }

		public T Pick<T>(T[] items) { return items[Next(items.Length)]; }
	}
}
