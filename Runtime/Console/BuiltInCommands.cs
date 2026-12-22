using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Frauma.Dev {
	internal static class BuiltInCommands {
		[DevCommand("help", "Lists all commands, or explains one")]
		private static void Help(string command = "") {
			if (command == "") {
				foreach (var c in DevConsole.Commands)
					DevConsole.Log(c.UsageAndDescription);
				return;
			}

			var found = DevCommand.Find(DevConsole.Commands, command.TrimStart('/'));
			if (found == null)
				DevConsole.LogError($"Unknown command: {command}");
			else
				DevConsole.Log(found.UsageAndDescription);
		}

		[DevCommand("clear", "Clears the output")]
		private static void Clear() => DevConsole.Clear();

		[DevCommand("profiler", "Shows or hides the runtime profiler")]
		private static string Profiler(bool? on = null) {
			var profiler = RuntimeProfiler.Instance;
			bool show = on ?? (profiler == null || !profiler.enabled);

			if (profiler != null)
				profiler.enabled = show;
			else if (show)
				new GameObject("RuntimeProfiler").AddComponent<RuntimeProfiler>();
			return "Profiler " + (show ? "on" : "off");
		}

		[DevCommand("timescale", "Sets the speed of game time, 1 is normal")]
		private static void TimeScale(float value) {
			if (!(value >= 0f && value <= 100f)) {
				DevConsole.LogError("The time scale must be between 0 and 100");
				return;
			}
			Time.timeScale = value;
			DevConsole.Log("Time scale set to " + value.ToString(CultureInfo.InvariantCulture));
		}

		[DevCommand("scene", "Loads a scene from the build")]
		private static void Scene(string name) {
			if (!Application.CanStreamedLevelBeLoaded(name)) {
				DevConsole.LogError($"Scene '{name}' is not in the build");
				return;
			}
			SceneManager.LoadScene(name);
			DevConsole.Log($"Loading scene {name}");
		}

		[DevCommand("tp", "Moves an object to a world position")]
		private static void Teleport(string @object, float x, float y, float z) {
			var target = GameObject.Find(@object);
			if (target == null) {
				DevConsole.LogError($"No active object named '{@object}'");
				return;
			}
			target.transform.position = new Vector3(x, y, z);
			DevConsole.Log(string.Format(CultureInfo.InvariantCulture, "Teleported {0} to {1} {2} {3}", target.name, x, y, z));
		}

		[DevCommand("quit", "Quits the game")]
		private static void Quit() {
#if UNITY_EDITOR
			UnityEditor.EditorApplication.isPlaying = false;
#else
			Application.Quit();
#endif
		}
	}
}
