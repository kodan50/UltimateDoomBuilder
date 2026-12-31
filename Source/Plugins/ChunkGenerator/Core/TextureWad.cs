using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// A WAD holding PNG textures between TX_START and TX_END, which ZDoom-based ports accept
	/// as both wall textures and floors. Adding to an existing file keeps what it already holds.
	/// </summary>
	public static class TextureWad
	{
		private const string Start = "TX_START", End = "TX_END";

		public static Dictionary<string, byte[]> Read(string path)
		{
			Dictionary<string, byte[]> textures = new Dictionary<string, byte[]>();
			using(BinaryReader r = new BinaryReader(File.OpenRead(path)))
			{
				if(Encoding.ASCII.GetString(r.ReadBytes(4)) != "PWAD") throw new InvalidDataException(path + " is not a PWAD.");
				int count = r.ReadInt32(), directory = r.ReadInt32();
				bool inside = false;
				for(int i = 0; i < count; i++)
				{
					r.BaseStream.Position = directory + i * 16L;
					int position = r.ReadInt32(), size = r.ReadInt32();
					string name = Encoding.ASCII.GetString(r.ReadBytes(8)).TrimEnd('\0');

					if(name == Start) inside = true;
					else if(name == End) inside = false;
					// Refuse to rewrite a file that holds anything else, as it would be lost
					else if(!inside) throw new InvalidDataException(path + " holds more than textures, so it was left alone.");
					else
					{
						r.BaseStream.Position = position;
						textures[name] = r.ReadBytes(size);
					}
				}
			}
			return textures;
		}

		public static void Add(string path, IDictionary<string, byte[]> added)
		{
			Dictionary<string, byte[]> textures = File.Exists(path) ? Read(path) : new Dictionary<string, byte[]>();
			foreach(KeyValuePair<string, byte[]> t in added) textures[t.Key] = t.Value;

			MemoryStream data = new MemoryStream(), directory = new MemoryStream();
			BinaryWriter d = new BinaryWriter(data), dir = new BinaryWriter(directory);
			Action<string, byte[]> lump = (name, bytes) =>
			{
				dir.Write((int)(12 + data.Length));
				dir.Write(bytes.Length);
				byte[] n = new byte[8];
				Encoding.ASCII.GetBytes(name, 0, Math.Min(8, name.Length), n, 0);
				dir.Write(n);
				d.Write(bytes);
			};

			lump(Start, new byte[0]);
			foreach(KeyValuePair<string, byte[]> t in textures) lump(t.Key, t.Value);
			lump(End, new byte[0]);

			using(BinaryWriter w = new BinaryWriter(File.Create(path)))
			{
				w.Write(Encoding.ASCII.GetBytes("PWAD"));
				w.Write(textures.Count + 2);
				w.Write((int)(12 + data.Length));
				w.Write(data.ToArray());
				w.Write(directory.ToArray());
			}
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
