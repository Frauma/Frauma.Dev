using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Assemblies;

namespace Frauma.Dev {
	internal class DevCommand {
		private static readonly string[] boolChoices = { "on", "off" };

		public readonly string name;
		public readonly string usage;
		public readonly string description;

		public string UsageAndDescription => description == "" ? usage : $"{usage} - {description}";

		private readonly MethodInfo method;
		private readonly ParameterInfo[] parameters;

		private DevCommand(DevCommandAttribute attribute, MethodInfo method) {
			this.method = method;
			parameters = method.GetParameters();
			name = attribute.Name;
			description = attribute.Description;
			usage = "/" + name + string.Concat(parameters.Select(p => p.HasDefaultValue ? $" [{p.Name}]" : $" <{p.Name}>"));
		}

		public static List<DevCommand> FindAll() {
			var commands = new List<DevCommand>();
			var own = typeof(DevCommand).Assembly;
			string ownName = own.GetName().Name;

			foreach (var assembly in CurrentAssemblies.GetLoadedAssemblies()) {
				if (assembly != own && !assembly.GetReferencedAssemblies().Any(r => r.Name == ownName)) continue;

				foreach (var type in assembly.GetTypes()) {
					foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)) {
						var attribute = method.GetCustomAttribute<DevCommandAttribute>();
						if (attribute == null) continue;

						var unsupported = method.GetParameters().FirstOrDefault(p => !IsSupported(ValueType(p)));
						if (unsupported != null)
							Debug.LogError($"Dev command '{attribute.Name}' skipped: parameter '{unsupported.Name}' has unsupported type {unsupported.ParameterType}.");
						else if (Find(commands, attribute.Name) != null)
							Debug.LogError($"Dev command '{attribute.Name}' on {type}.{method.Name} skipped: the name is already taken.");
						else
							commands.Add(new DevCommand(attribute, method));
					}
				}
			}

			commands.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
			return commands;
		}

		public static DevCommand Find(List<DevCommand> commands, string name) =>
			commands.Find(c => c.name.Equals(name, StringComparison.OrdinalIgnoreCase));

		// The last word is the one being typed: empty when the line ends in a space.
		public static List<string> Split(string line, out int lastWordStart) {
			var words = new List<string>();
			int i = line.StartsWith("/", StringComparison.Ordinal) ? 1 : 0;
			do {
				while (i < line.Length && line[i] == ' ') i++;
				lastWordStart = i;

				bool quoted = i < line.Length && line[i] == '"';
				if (quoted) i++;
				int start = i;
				while (i < line.Length && line[i] != (quoted ? '"' : ' ')) i++;
				words.Add(line.Substring(start, i - start));
				if (quoted && i < line.Length) i++;
			} while (i < line.Length);
			return words;
		}

		public IEnumerable<string> Choices(int index) {
			if (index >= parameters.Length) return Array.Empty<string>();

			var type = ValueType(parameters[index]);
			if (type == typeof(bool)) return boolChoices;
			return type.IsEnum ? Enum.GetNames(type) : Array.Empty<string>();
		}

		public bool TryParse(List<string> words, out object[] args, out string error) {
			args = new object[parameters.Length];
			error = null;

			if (words.Count - 1 > parameters.Length) {
				error = "Too many arguments";
				return false;
			}

			for (int i = 0; i < parameters.Length; i++) {
				var parameter = parameters[i];
				if (i + 1 < words.Count) {
					if (TryParse(words[i + 1], ValueType(parameter), out args[i])) continue;
					error = $"Invalid {parameter.Name}: {words[i + 1]}";
					return false;
				}
				if (!parameter.HasDefaultValue) {
					error = $"Missing argument: {parameter.Name}";
					return false;
				}
				args[i] = parameter.DefaultValue;
			}
			return true;
		}

		public object Invoke(object[] args) => method.Invoke(null, args);

		private static Type ValueType(ParameterInfo parameter) =>
			Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType;

		private static bool IsSupported(Type type) =>
			type == typeof(string) || type == typeof(int) || type == typeof(float) || type == typeof(bool) || type.IsEnum;

		private static bool TryParse(string word, Type type, out object value) {
			value = null;
			if (type == typeof(string)) {
				value = word;
			}
			else if (type == typeof(int)) {
				if (int.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number)) value = number;
			}
			else if (type == typeof(float)) {
				if (float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float number)) value = number;
			}
			else if (type == typeof(bool)) {
				if (word.Equals("on", StringComparison.OrdinalIgnoreCase)) value = true;
				else if (word.Equals("off", StringComparison.OrdinalIgnoreCase)) value = false;
				else if (bool.TryParse(word, out bool flag)) value = flag;
			}
			else {
				string match = Array.Find(Enum.GetNames(type), n => n.Equals(word, StringComparison.OrdinalIgnoreCase));
				if (match != null) value = Enum.Parse(type, match);
			}
			return value != null;
		}
	}
}
