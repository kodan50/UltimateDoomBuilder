using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// Asks a local image server for pictures through the Automatic1111 style interface, which
	/// stable-diffusion.cpp's sd-server (as used by GenerativeWorkbench) and others provide.
	/// </summary>
	public class TextureClient
	{
		private readonly string url;

		public TextureClient(string url)
		{
			this.url = url.Trim().TrimEnd('/');
		}

		/// <summary>The loaded model, to show which server is being used. Throws if there is no server.</summary>
		public string ModelName()
		{
			string json = Send("/sdapi/v1/sd-models", null, 5000);
			Match m = Regex.Match(json, "\"(?:model_name|title)\"\\s*:\\s*\"([^\"]*)\"");
			return m.Success ? m.Groups[1].Value : "unknown model";
		}

		/// <summary>Returns the bytes of a PNG picture.</summary>
		public byte[] Generate(string prompt, int size, int steps, int seed)
		{
			string body = string.Format(CultureInfo.InvariantCulture,
				"{{\"prompt\":{0},\"steps\":{1},\"cfg_scale\":1.0,\"width\":{2},\"height\":{2},\"seed\":{3}}}",
				Quote(prompt), steps, size, seed);
			// The first picture can take minutes while the model loads
			return Picture(Send("/sdapi/v1/txt2img", body, 600000));
		}

		private static byte[] Picture(string json)
		{
			Match m = Regex.Match(json, "\"images\"\\s*:\\s*\\[\\s*\"");
			int end = m.Success ? json.IndexOf('"', m.Index + m.Length) : -1;
			if(end < 0) throw new InvalidDataException("The server answered without a picture.");
			return Convert.FromBase64String(json.Substring(m.Index + m.Length, end - m.Index - m.Length).Replace("\\/", "/"));
		}

		/// <summary>Makes a variation of a picture. Strength runs from 0 (unchanged) to 1 (ignore the picture).</summary>
		public byte[] Refine(byte[] picture, string prompt, double strength, int size, int steps, int seed)
		{
			string body = string.Format(CultureInfo.InvariantCulture,
				"{{\"prompt\":{0},\"init_images\":[\"{1}\"],\"denoising_strength\":{2},\"steps\":{3},\"cfg_scale\":1.0,\"width\":{4},\"height\":{4},\"seed\":{5}}}",
				Quote(prompt), Convert.ToBase64String(picture), strength, steps, size, seed);
			return Picture(Send("/sdapi/v1/img2img", body, 600000));
		}

		private static string Quote(string text)
		{
			StringBuilder b = new StringBuilder("\"");
			foreach(char c in text)
			{
				if(c == '"' || c == '\\') b.Append('\\').Append(c);
				else if(c < 32) b.Append(' ');
				else b.Append(c);
			}
			return b.Append('"').ToString();
		}

		private string Send(string path, string body, int timeout)
		{
			HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url + path);
			request.Proxy = null;
			request.Timeout = timeout;
			request.ReadWriteTimeout = timeout;
			if(body != null)
			{
				request.Method = "POST";
				request.ContentType = "application/json";
				byte[] bytes = Encoding.UTF8.GetBytes(body);
				using(Stream s = request.GetRequestStream()) s.Write(bytes, 0, bytes.Length);
			}
			using(WebResponse response = request.GetResponse())
			using(StreamReader reader = new StreamReader(response.GetResponseStream()))
				return reader.ReadToEnd();
		}
	}
}
