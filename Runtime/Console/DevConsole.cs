using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Frauma.Dev {
	/// <include file='../../Docs~/docs.xml' path='docs/member[@name="DevConsole"]/*'/>
	[DefaultExecutionOrder(-10000)]
	public partial class DevConsole : MonoBehaviour {
		private struct Entry {
			public string text;
			public Color color;
			public float time;
		}

		private const int MaxEntries = 100;
		private const int MaxVisibleMatches = 10;
		private const float VisibleSeconds = 6f;
		private const float FadeSeconds = 1f;
		private const float RepeatDelay = 0.4f;
		private const float RepeatInterval = 0.04f;

		private static readonly Color errorColor = new Color(1f, 0.33f, 0.33f);
		private static readonly Color hintColor = new Color(0.67f, 0.67f, 0.67f);
		private static readonly Color selectedColor = new Color(1f, 1f, 0.33f);

		// Create assigns it every session. A cleanup running after Create would disable the console.
		[NoAutoStaticsCleanup]
		private static DevConsole instance;

		/// <include file='../../Docs~/docs.xml' path='docs/member[@name="DevConsole.OnToggled"]/*'/>
		[AutoStaticsCleanup]
		public static event Action<bool> OnToggled;

		/// <include file='../../Docs~/docs.xml' path='docs/member[@name="DevConsole.IsOpen"]/*'/>
		public static bool IsOpen => instance != null && instance.open;

		internal static List<DevCommand> Commands => instance.commands ??= DevCommand.FindAll();

		private bool open;
		private List<DevCommand> commands;
		private readonly List<Entry> feed = new();

		private Keyboard keyboard;
		private bool toggleHeld;
		private char toggleChar;
		private bool deadKeyPending;
		private float repeatAt;

		private string input = "";
		private int caret;
		private float lastEditTime;
		private readonly List<string> history = new();
		private int historyIndex;
		private string draft;

		private readonly List<string> matches = new();
		private int matchIndex;
		private int matchStart;
		private bool matchingCommands;
		private string hint = "";

		private GUIStyle style;
		private readonly GUIContent content = new();
		private int lastScreenHeight;
		private float lineHeight;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
		private static void Create() {
			if (!Debug.isDebugBuild) return;

			instance = new GameObject("DevConsole").AddComponent<DevConsole>();
			DontDestroyOnLoad(instance.gameObject);
		}

		/// <include file='../../Docs~/docs.xml' path='docs/member[@name="DevConsole.Log"]/*'/>
		public static void Log(string message) => AddEntry(message, Color.white);

		internal static void LogError(string message) => AddEntry(message, errorColor);

		internal static void Clear() => instance.feed.Clear();

		private static void AddEntry(string message, Color color) {
			if (instance == null) return;

			var feed = instance.feed;
			if (feed.Count == MaxEntries) feed.RemoveAt(0);
			feed.Add(new Entry { text = message, color = color, time = Time.unscaledTime });
		}

		void Awake() {
			useGUILayout = false;
		}

		void OnDisable() {
			SetKeyboard(null);
		}

		void Update() {
			if (Keyboard.current != keyboard) SetKeyboard(Keyboard.current);
			if (keyboard == null) return;

			UpdateToggleKey();
			if (open) UpdateInput();
		}

		private void SetKeyboard(Keyboard value) {
			if (keyboard != null) keyboard.onTextInput -= OnTextInput;
			keyboard = value;
			if (keyboard != null) keyboard.onTextInput += OnTextInput;
		}

		private void UpdateToggleKey() {
			var key = keyboard.backquoteKey;
			if (key.wasPressedThisFrame) {
				toggleHeld = true;
				deadKeyPending = false;
				SetOpen(!open);
			}
			if (toggleHeld && !key.isPressed) {
				toggleHeld = false;
				// A dead key types nothing by itself, its accent arrives with the next key.
				deadKeyPending = toggleChar == '\0';
				toggleChar = '\0';
			}
		}

		// Runs during the Input System update, before Update.
		private void OnTextInput(char c) {
			if (keyboard.backquoteKey.isPressed) {
				if (toggleChar == '\0') toggleChar = c;
				if (c == toggleChar) return;
			}
			else if (deadKeyPending) {
				deadKeyPending = false;
				c = c.ToString().Normalize(NormalizationForm.FormD)[0];
				if (char.IsSymbol(c)) return;
			}

			if (open && !char.IsControl(c)) Insert(c.ToString());
		}

		private void SetOpen(bool value) {
			open = value;
			if (open) {
				historyIndex = history.Count;
				SetInput("/");
			}
			OnToggled?.Invoke(open);
		}

		private void UpdateInput() {
			if (keyboard.escapeKey.wasPressedThisFrame) {
				SetOpen(false);
			}
			else if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame) {
				SetOpen(false);
				Submit(input.Trim());
			}
			else if (keyboard.tabKey.wasPressedThisFrame) {
				CompleteNext();
			}
			else if (keyboard.ctrlKey.isPressed && !keyboard.altKey.isPressed && keyboard.vKey.wasPressedThisFrame) {
				Insert(GUIUtility.systemCopyBuffer.Replace("\r", "").Replace('\n', ' '));
			}
			else if (IsTriggered(keyboard.backspaceKey)) {
				if (caret > 0) Edit(input.Remove(caret - 1, 1), caret - 1);
			}
			else if (IsTriggered(keyboard.deleteKey)) {
				if (caret < input.Length) Edit(input.Remove(caret, 1), caret);
			}
			else if (IsTriggered(keyboard.leftArrowKey)) {
				Edit(input, Mathf.Max(caret - 1, 0));
			}
			else if (IsTriggered(keyboard.rightArrowKey)) {
				Edit(input, Mathf.Min(caret + 1, input.Length));
			}
			else if (keyboard.homeKey.wasPressedThisFrame) {
				Edit(input, 0);
			}
			else if (keyboard.endKey.wasPressedThisFrame) {
				Edit(input, input.Length);
			}
			else if (IsTriggered(keyboard.upArrowKey)) {
				if (historyIndex == 0) return;
				if (historyIndex == history.Count) draft = input;
				historyIndex--;
				SetInput(history[historyIndex]);
			}
			else if (IsTriggered(keyboard.downArrowKey)) {
				if (historyIndex == history.Count) return;
				historyIndex++;
				SetInput(historyIndex == history.Count ? draft : history[historyIndex]);
			}
		}

		private bool IsTriggered(KeyControl key) {
			bool pressed = key.wasPressedThisFrame;
			if (!pressed && !(key.isPressed && Time.unscaledTime >= repeatAt)) return false;

			repeatAt = Time.unscaledTime + (pressed ? RepeatDelay : RepeatInterval);
			return true;
		}

		private void Insert(string text) => Edit(input.Insert(caret, text), caret + text.Length);

		private void SetInput(string text) => Edit(text, text.Length);

		private void Edit(string text, int newCaret) {
			input = text;
			caret = newCaret;
			lastEditTime = Time.unscaledTime;
			UpdateMatches();
		}

		private void UpdateMatches() {
			matches.Clear();
			matchIndex = -1;

			var words = DevCommand.Split(input.Substring(0, caret), out matchStart);
			string word = words[words.Count - 1];
			matchingCommands = words.Count == 1;

			if (matchingCommands) {
				foreach (var command in Commands)
					AddMatch(command.name, word);
				UpdateHint(matches.Count > 0 ? matches[0] : word);
			}
			else {
				var command = DevCommand.Find(Commands, words[0]);
				if (command != null) {
					foreach (string choice in command.Choices(words.Count - 2))
						AddMatch(choice, word);
				}
				UpdateHint(words[0]);
			}
		}

		private void AddMatch(string candidate, string word) {
			if (candidate.StartsWith(word, StringComparison.OrdinalIgnoreCase)) matches.Add(candidate);
		}

		private void UpdateHint(string commandName) {
			hint = DevCommand.Find(Commands, commandName)?.UsageAndDescription ?? "";
		}

		private void CompleteNext() {
			if (matches.Count == 0) return;

			matchIndex = (matchIndex + 1) % matches.Count;
			string match = matches[matchIndex];
			input = input.Remove(matchStart, caret - matchStart).Insert(matchStart, match);
			caret = matchStart + match.Length;
			lastEditTime = Time.unscaledTime;
			if (matchingCommands) UpdateHint(match);
		}

		private void Submit(string line) {
			var words = DevCommand.Split(line, out _);
			if (words[0] == "") return;

			if (history.Count == 0 || history[history.Count - 1] != line) history.Add(line);

			var command = DevCommand.Find(Commands, words[0]);
			if (command == null) {
				LogError($"Unknown command: {words[0]}. Type /help for a list of commands.");
				return;
			}
			if (!command.TryParse(words, out object[] args, out string error)) {
				LogError(error);
				LogError("Usage: " + command.usage);
				return;
			}

			try {
				if (command.Invoke(args) is string result) Log(result);
			}
			catch (TargetInvocationException e) {
				Debug.LogException(e.InnerException);
				LogError($"/{command.name} failed: {e.InnerException.Message}");
			}
		}

		void OnGUI() {
			if (Event.current.type != EventType.Repaint) return;
			if (!open && (feed.Count == 0 || Alpha(feed[feed.Count - 1]) <= 0f)) return;

			if (Screen.height != lastScreenHeight) UpdateStyle();
			GUI.depth = -1000;

			float margin = lineHeight * 0.25f;
			float bottom = Screen.height - margin;
			if (open) {
				bottom -= lineHeight;
				DrawInput(new Rect(margin, bottom, Screen.width - margin * 2f, lineHeight));
				bottom = DrawMatches(margin, bottom - margin) - margin;
			}
			DrawFeed(margin, bottom);
			GUI.color = Color.white;
		}

		private void UpdateStyle() {
			lastScreenHeight = Screen.height;
			int fontSize = Mathf.Max(10, Mathf.RoundToInt(lastScreenHeight * 2f / 120f));
			int pad = Mathf.Max(2, fontSize / 5);

			style = new GUIStyle() {
				fontSize = fontSize,
				padding = new RectOffset(pad * 2, pad * 2, pad, pad),
				richText = false,
				wordWrap = false
			};
			style.normal.textColor = Color.white;
			content.text = "/";
			lineHeight = style.CalcSize(content).y;
		}

		private void DrawInput(Rect bar) {
			DrawBackground(bar, 1f);

			content.text = input;
			var area = new Rect(0f, 0f, bar.width, bar.height);
			float caretX = style.GetCursorPixelPosition(area, content, caret).x;
			float scroll = Mathf.Max(0f, caretX + style.padding.right - bar.width);

			GUI.BeginGroup(bar);
			area.x = -scroll;
			DrawText(area, Color.white);
			if ((Time.unscaledTime - lastEditTime) % 1f < 0.5f) {
				float width = Mathf.Max(1f, style.fontSize / 10f);
				GUI.DrawTexture(new Rect(caretX - scroll, style.padding.top, width, bar.height - style.padding.vertical), Texture2D.whiteTexture);
			}
			GUI.EndGroup();
		}

		private float DrawMatches(float x, float bottom) {
			if (hint != "") bottom = DrawLine(hint, x, bottom, hintColor);

			int first = Mathf.Max(0, matchIndex - MaxVisibleMatches + 1);
			int last = Mathf.Min(first + MaxVisibleMatches, matches.Count) - 1;
			for (int i = last; i >= first; i--)
				bottom = DrawLine(matches[i], x, bottom, i == matchIndex ? selectedColor : hintColor);
			return bottom;
		}

		private float DrawLine(string text, float x, float bottom, Color color) {
			content.text = text;
			var rect = new Rect(x, bottom - lineHeight, style.CalcSize(content).x, lineHeight);
			DrawBackground(rect, 1f);
			DrawText(rect, color);
			return rect.y;
		}

		private void DrawFeed(float x, float bottom) {
			float width = Screen.width * 0.5f;
			float top = Screen.height * 0.4f;

			style.wordWrap = true;
			for (int i = feed.Count - 1; i >= 0; i--) {
				var entry = feed[i];
				float alpha = open ? 1f : Alpha(entry);
				if (alpha <= 0f) break;

				content.text = entry.text;
				float height = style.CalcHeight(content, width);
				bottom -= height;
				if (bottom < top) break;

				var rect = new Rect(x, bottom, width, height);
				DrawBackground(rect, alpha);
				entry.color.a = alpha;
				DrawText(rect, entry.color);
			}
			style.wordWrap = false;
		}

		private static float Alpha(Entry entry) =>
			Mathf.Clamp01((entry.time + VisibleSeconds - Time.unscaledTime) / FadeSeconds);

		private static void DrawBackground(Rect rect, float alpha) {
			GUI.color = new Color(0f, 0f, 0f, 0.5f * alpha);
			GUI.DrawTexture(rect, Texture2D.whiteTexture);
		}

		private void DrawText(Rect rect, Color color) {
			GUI.color = color;
			style.Draw(rect, content, false, false, false, false);
		}
	}
}
