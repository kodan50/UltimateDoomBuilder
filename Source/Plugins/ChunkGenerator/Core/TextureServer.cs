using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace CodeImp.DoomBuilder.ChunkGenerator
{
	/// <summary>
	/// Finds something that can make pictures: a server already answering, an installed
	/// GenerativeWorkbench, or a folder holding its image program and model. Only what was started
	/// here is ever stopped again.
	/// </summary>
	public static class TextureServer
	{
		private const int OwnPort = 8197;

		// Models that work with the client's few steps and low guidance
		private static readonly string[] Models = { "z-image-turbo", "z-image-turbo-q8", "flux2-klein", "flux2-klein-q8" };

		private static Process owned;       // an sd-server started directly
		private static string ownedthrough; // the workbench that was asked to start one

		/// <summary>The installed GenerativeWorkbench's launcher, or null.</summary>
		public static string FindWorkbench()
		{
			List<string> candidates = new List<string>();
			try
			{
				using(RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\GenerativeWorkbench"))
					if(key != null && key.GetValue("InstallLocation") != null)
						candidates.Add(Path.Combine(key.GetValue("InstallLocation").ToString(), "workbench.cmd"));
			}
			catch(Exception) { }

			candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\GenerativeWorkbench\workbench.cmd"));
			foreach(string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
				if(folder.Trim().Length > 0) candidates.Add(folder.Trim().Trim('"') + "\\workbench.cmd");

			foreach(string c in candidates)
				if(File.Exists(c)) return c;
			return null;
		}

		private static string Server(string imagegen)
		{
			foreach(string folder in new[] { "stable-diffusion.cpp-cuda", "stable-diffusion.cpp" })
			{
				string path = Path.Combine(imagegen, folder, "sd-server.exe");
				if(File.Exists(path)) return path;
			}
			return null;
		}

		/// <summary>True when the folder holds both the image program and the Z-Image Turbo model.</summary>
		public static bool IsImageFolder(string imagegen)
		{
			if(string.IsNullOrEmpty(imagegen) || !Directory.Exists(imagegen)) return false;
			return Server(imagegen) != null && ModelArguments(imagegen) != null;
		}

		private static string ModelArguments(string imagegen)
		{
			string models = Path.Combine(imagegen, "models");
			string diffusion = Path.Combine(models, @"diffusion_models\z_image_turbo-Q4_K.gguf");
			string text = Path.Combine(models, @"text_encoders\Qwen3-4B-Instruct-2507-Q4_K_M.gguf");
			string vae = Path.Combine(models, @"vae\z-image-ae.safetensors");
			if(!File.Exists(diffusion) || !File.Exists(text) || !File.Exists(vae)) return null;
			return "--diffusion-model \"" + diffusion + "\" --llm \"" + text + "\" --vae \"" + vae + "\"";
		}

		/// <summary>The first usable image folder among the one chosen earlier and the usual places.</summary>
		public static string FindImageFolder(string chosen)
		{
			List<string> candidates = new List<string> { chosen, Environment.GetEnvironmentVariable("CHUNKGEN_IMAGEGEN") };
			string workbench = FindWorkbench();
			if(workbench != null) candidates.Add(Path.Combine(Path.GetDirectoryName(workbench), "ImageGen"));
			foreach(DriveInfo drive in DriveInfo.GetDrives())
			{
				if(drive.DriveType != DriveType.Fixed) continue;
				foreach(string folder in new[] { @"GenerativeWorkbench", @"My Programs\GenerativeWorkbench", @"Programs\GenerativeWorkbench" })
					candidates.Add(Path.Combine(drive.Name, folder, "ImageGen"));
			}

			foreach(string c in candidates)
				if(IsImageFolder(c)) return c;
			return null;
		}

		public static bool Answers(string url)
		{
			try { new TextureClient(url).ModelName(); return true; }
			catch(Exception) { return false; }
		}

		/// <summary>
		/// Returns the address of a server ready to make pictures, starting one if needed.
		/// Throws InvalidOperationException, with the reason, when there is no way to get one.
		/// This can take minutes, so call it away from the window.
		/// </summary>
		public static string Ensure(string url, string imagefolder, Action<string> progress)
		{
			if(Answers(url)) return url;

			string reason = "GenerativeWorkbench is not installed.";
			string workbench = FindWorkbench();
			if(workbench != null)
			{
				string status = Run(workbench, "status --json", 60000);
				Match running = Regex.Match(status, "\"running\"\\s*:\\s*\\[(.*?)\\]", RegexOptions.Singleline);
				if(running.Success && running.Groups[1].Value.Trim().Length > 0)
				{
					Match image = Regex.Match(running.Groups[1].Value, "\"url\"\\s*:\\s*\"([^\"]+)\"");
					Match loaded = Regex.Match(running.Groups[1].Value, "\"model\"\\s*:\\s*\"([^\"]+)\"");
					// Other models need other settings, and would give poor pictures with these
					if(image.Success && loaded.Success && Array.IndexOf(Models, loaded.Groups[1].Value) >= 0 && Answers(image.Groups[1].Value))
						return image.Groups[1].Value;
					// Loading a second model beside it would likely run the graphics card out of memory
					throw new InvalidOperationException("GenerativeWorkbench is running " + (loaded.Success ? loaded.Groups[1].Value : "something else") +
						". Stop it there first, then try again.");
				}

				string list = Run(workbench, "list --json", 60000);
				foreach(string model in Models)
				{
					if(!Regex.IsMatch(list, "\"name\"\\s*:\\s*\"" + Regex.Escape(model) + "\"\\s*,\\s*\"installed\"\\s*:\\s*true")) continue;

					progress("Asking GenerativeWorkbench to start " + model + "...");
					string started = Run(workbench, "start " + model + " --json --extra=--circular", 660000);
					Match address = Regex.Match(started, "\"url\"\\s*:\\s*\"([^\"]+)\"");
					if(!address.Success) throw new InvalidOperationException("GenerativeWorkbench could not start " + model + ".");
					if(!Regex.IsMatch(started, "\"already_running\"\\s*:\\s*true")) ownedthrough = workbench;
					return address.Groups[1].Value;
				}
				reason = "GenerativeWorkbench has no suitable image model (for example: workbench install z-image-turbo).";
			}

			string folder = FindImageFolder(imagefolder);
			if(folder == null) throw new InvalidOperationException(reason);

			progress("Starting the image model from " + folder + "...");
			return Start(folder);
		}

		private static string Start(string folder)
		{
			Stop();
			ProcessStartInfo info = new ProcessStartInfo(Server(folder),
				ModelArguments(folder) + " --listen-ip 127.0.0.1 --listen-port " + OwnPort + " --offload-to-cpu --circular")
			{
				UseShellExecute = false,
				CreateNoWindow = true
			};
			owned = Process.Start(info);

			string url = "http://127.0.0.1:" + OwnPort;
			for(int i = 0; i < 300; i++)
			{
				if(owned.HasExited) break;
				if(Answers(url)) return url;
				Thread.Sleep(1000);
			}
			Stop();
			throw new InvalidOperationException("The image server did not start. The graphics card may be short of memory.");
		}

		/// <summary>Stops whatever was started here, and nothing else.</summary>
		public static void Stop()
		{
			try
			{
				if(owned != null && !owned.HasExited) owned.Kill();
				if(ownedthrough != null) Run(ownedthrough, "stop image", 60000);
			}
			catch(Exception) { }
			owned = null;
			ownedthrough = null;
		}

		private static string Run(string workbench, string arguments, int timeout)
		{
			ProcessStartInfo info = new ProcessStartInfo("cmd.exe", "/c \"\"" + workbench + "\" " + arguments + "\"")
			{
				UseShellExecute = false,
				CreateNoWindow = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true
			};
			StringBuilder output = new StringBuilder();
			using(Process p = new Process { StartInfo = info })
			{
				p.OutputDataReceived += (s, e) => { if(e.Data != null) lock(output) output.AppendLine(e.Data); };
				p.ErrorDataReceived += (s, e) => { };
				p.Start();
				p.BeginOutputReadLine();
				p.BeginErrorReadLine();
				// Only the launcher is waited for: a server it leaves behind may keep the pipes open
				if(!p.WaitForExit(timeout)) throw new InvalidOperationException("GenerativeWorkbench did not answer.");
				Thread.Sleep(200);
			}
			lock(output) return output.ToString();
		}
	}
}
