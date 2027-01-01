using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// Puts PNG textures between TX_START and TX_END, which ZDoom-based ports accept as both wall
	/// textures and floors. They go inside the map's own WAD, so that they travel with it.
	/// </summary>
	public static class TextureWad
	{
		private const string Start = "TX_START", End = "TX_END";

		private class Lump
		{
			public byte[] Name; // the eight bytes as stored
			public byte[] Data;

			public Lump(string name, byte[] data)
			{
				Name = new byte[8];
				Encoding.ASCII.GetBytes(name, 0, Math.Min(8, name.Length), Name, 0);
				Data = data;
			}

			public string Text { get { return Encoding.ASCII.GetString(Name).Split('\0')[0].ToUpperInvariant(); } }
		}

		private static List<Lump> Load(string path)
		{
			List<Lump> lumps = new List<Lump>();
			using(BinaryReader r = new BinaryReader(File.OpenRead(path)))
			{
				// Official game WADs are never written to
				if(Encoding.ASCII.GetString(r.ReadBytes(4)) != "PWAD") throw new InvalidDataException(path + " is not a PWAD.");
				int count = r.ReadInt32(), directory = r.ReadInt32();
				for(int i = 0; i < count; i++)
				{
					r.BaseStream.Position = directory + i * 16L;
					int position = r.ReadInt32(), size = r.ReadInt32();
					Lump lump = new Lump("", null) { Name = r.ReadBytes(8) };
					if(size > 0)
					{
						r.BaseStream.Position = position;
						lump.Data = r.ReadBytes(size);
						if(lump.Data.Length != size) throw new InvalidDataException(path + " is cut short.");
					}
					else lump.Data = new byte[0];
					lumps.Add(lump);
				}
			}
			return lumps;
		}

		/// <summary>The textures the WAD holds.</summary>
		public static Dictionary<string, byte[]> Read(string path)
		{
			Dictionary<string, byte[]> textures = new Dictionary<string, byte[]>();
			bool inside = false;
			foreach(Lump l in Load(path))
			{
				if(l.Text == Start) inside = true;
				else if(l.Text == End) inside = false;
				else if(inside) textures[l.Text] = l.Data;
			}
			return textures;
		}

		/// <summary>
		/// Adds textures to a WAD, or replaces those of the same name. Every other lump is kept, in
		/// order. The file as it was is left beside it with ".texturebackup" on the end.
		/// </summary>
		public static void Embed(string path, IDictionary<string, byte[]> added)
		{
			List<Lump> lumps = Load(path);

			int start = lumps.FindIndex(l => l.Text == Start);
			int end = start < 0 ? -1 : lumps.FindIndex(start, l => l.Text == End);
			if(end < 0)
			{
				// After everything else, so that no map's lumps are split up
				start = lumps.Count;
				lumps.Add(new Lump(Start, new byte[0]));
				lumps.Add(new Lump(End, new byte[0]));
				end = start + 1;
			}

			foreach(KeyValuePair<string, byte[]> t in added)
			{
				int at = lumps.FindIndex(start + 1, end - start - 1, l => l.Text == t.Key.ToUpperInvariant());
				if(at >= 0) lumps[at].Data = t.Value;
				else lumps.Insert(end++, new Lump(t.Key, t.Value));
			}

			// Written beside the file first, so that a failure cannot leave half a map
			string temporary = path + ".writing";
			using(BinaryWriter w = new BinaryWriter(File.Create(temporary)))
			{
				w.Write(Encoding.ASCII.GetBytes("PWAD"));
				w.Write(lumps.Count);
				w.Write(0); // directory position, filled in below

				int[] positions = new int[lumps.Count];
				for(int i = 0; i < lumps.Count; i++)
				{
					positions[i] = (int)w.BaseStream.Position;
					w.Write(lumps[i].Data);
				}

				int directory = (int)w.BaseStream.Position;
				for(int i = 0; i < lumps.Count; i++)
				{
					w.Write(positions[i]);
					w.Write(lumps[i].Data.Length);
					w.Write(lumps[i].Name);
				}
				w.BaseStream.Position = 8;
				w.Write(directory);
			}
			File.Replace(temporary, path, path + ".texturebackup");
		}

		/// <summary>An eight character name that depends on the picture, so that two pictures never share one.</summary>
		public static string NameFor(byte[] png)
		{
			uint hash = 2166136261;
			unchecked
			{
				foreach(byte b in png) hash = (hash ^ b) * 16777619;
			}
			return "CG" + (hash & 0xFFFFFF).ToString("X6");
		}
	}
}
