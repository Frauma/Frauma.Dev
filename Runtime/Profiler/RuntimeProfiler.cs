using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Profiling;
using System.Collections.Generic;

namespace Frauma.Dev {
	public partial class RuntimeProfiler : MonoBehaviour {
		[AutoStaticsCleanup]
		private static RuntimeProfiler instance;
		public static RuntimeProfiler Instance => instance;

		[Header("Appearance")]
		[Range(0.5f, 3f)]
		[Tooltip("Scales fonts, padding and margins (not the panel width).")]
		public float uiScale = 1f;
		[Range(0.1f, 1f)]
		[Tooltip("Panel width as a fraction of the screen width.")]
		public float panelWidthFraction = 0.12f;
		[Tooltip("Semi-transparent panel behind the readouts.")]
		public Color backgroundColor = new(0f, 0f, 0f, 0.5f);
		[Tooltip("Number of samples kept in each graph.")]
		public int graphResolution = 128;
		[Tooltip("Unscaled graph height in pixels; scaled by UI Scale at draw time.")]
		public float graphHeight = 45f;

		[Header("Modules")]
		public FpsModule fps = new FpsModule();
		public VramModule vram = new VramModule();
		public RamModule ram = new RamModule();

		private ProfilerModule[] modules;

		private GUIStyle panelStyle;
		private GUIStyle valueStyle;
		private GUIStyle statsStyle;
		private int lastScreenHeight;
		private float lastUiScale;

		private Texture2D bgTexture;
		private Color bgTextureColor;

		private static readonly Color statsColor = new Color(0.72f, 0.72f, 0.72f);

		public GUIStyle ValueStyle => valueStyle;
		public GUIStyle StatsStyle => statsStyle;
		public float ScaledGraphHeight => graphHeight * uiScale;

		void Awake() {
			if (instance == null) {
				instance = this;
			}
			else {
				Destroy(gameObject);
			}
			DontDestroyOnLoad(gameObject);
		}

		void Start() {
			modules = new ProfilerModule[] { fps, vram, ram };
			foreach (var m in modules)
				m.Init(this, graphResolution);
			UpdateStyles();
		}

		void OnDestroy() {
			if (bgTexture != null) Destroy(bgTexture);
		}

		void Update() {
			float dt = Time.unscaledDeltaTime;
			foreach (var m in modules)
				m.Step(dt);

			// Refresh styles if screen resolution or scale changes
			if (Screen.height != lastScreenHeight || !Mathf.Approximately(uiScale, lastUiScale)) {
				UpdateStyles();
			}
		}

		private Texture2D GetBackgroundTexture() {
			if (bgTexture == null || bgTextureColor != backgroundColor) {
				if (bgTexture != null) Destroy(bgTexture);
				bgTexture = new Texture2D(1, 1);
				bgTexture.SetPixel(0, 0, backgroundColor);
				bgTexture.Apply();
				bgTextureColor = backgroundColor;
			}
			return bgTexture;
		}

		private void UpdateStyles() {
			lastScreenHeight = Screen.height;
			lastUiScale = uiScale;

			int fontSize = Mathf.Max(10, Mathf.RoundToInt(lastScreenHeight * 2f / 120f * uiScale));
			int pad = Mathf.RoundToInt(10 * uiScale);

			panelStyle = new GUIStyle() {
				padding = new RectOffset(pad, pad, pad, pad)
			};
			panelStyle.normal.background = GetBackgroundTexture();

			valueStyle = new GUIStyle() {
				alignment = TextAnchor.UpperLeft,
				fontSize = fontSize,
				fontStyle = FontStyle.Bold,
				wordWrap = true
			};

			statsStyle = new GUIStyle() {
				alignment = TextAnchor.UpperLeft,
				fontSize = Mathf.Max(9, Mathf.RoundToInt(fontSize * 0.8f)),
				wordWrap = true
			};
			statsStyle.normal.textColor = statsColor;
		}

		void OnGUI() {
			if (modules == null) return;

			// Ensure styles exist (handles assembly reloads in Editor)
			if (panelStyle == null) UpdateStyles();

			float margin = 10f * uiScale;
			float sectionGap = 8f * uiScale;
			float panelW = Screen.width * panelWidthFraction;

			GUILayout.BeginArea(new Rect(margin, margin, panelW, Screen.height));
			GUILayout.BeginVertical(panelStyle, GUILayout.Width(panelW));

			bool first = true;
			foreach (var m in modules) {
				if (!m.enabled) continue;
				if (!first) GUILayout.Space(sectionGap);
				m.Draw();
				first = false;
			}

			GUILayout.EndVertical();
			GUILayout.EndArea();
		}
	}

	// One row of the overlay: samples a value on its own cadence and draws a header + graph.
	// Config fields are serialized on the module so each appears as a foldout in the inspector.
	[System.Serializable]
	public abstract class ProfilerModule {
		public bool enabled = true;
		public bool showGraph = true;
		public Color color = Color.white;
		[Tooltip("Value mapped to the top of the graph. 0 = auto-scale to the peak.")]
		public float graphMax = 0f;
		[Tooltip("Seconds between samples. 0 = every frame.")]
		public float updateInterval = 1f;

		protected RuntimeProfiler P;
		protected GraphSeries series;
		private float timer;

		public void Init(RuntimeProfiler profiler, int graphResolution) {
			P = profiler;
			series = new GraphSeries(graphResolution);
		}

		protected abstract string Value { get; }
		protected abstract string Stats { get; }
		protected abstract void Sample(float dt);
		protected virtual Color BarColor(float value) => color;

		private float GraphMax => graphMax > 0f ? graphMax : series.Max() * 1.1f;

		public void Step(float dt) {
			if (!enabled) return;
			timer += dt;
			if (updateInterval <= 0f || timer >= updateInterval) {
				timer = 0f;
				Sample(dt);
			}
		}

		public void Draw() {
			P.ValueStyle.normal.textColor = color;
			GUILayout.Label(Value, P.ValueStyle);

			string stats = Stats;
			if (!string.IsNullOrEmpty(stats))
				GUILayout.Label(stats, P.StatsStyle);

			if (showGraph) {
				Rect area = GUILayoutUtility.GetRect(1f, P.ScaledGraphHeight, GUILayout.ExpandWidth(true));
				DrawBars(area);
			}
		}

		private void DrawBars(Rect area) {
			if (Event.current.type != EventType.Repaint) return;

			// Darker inset so the graph reads as its own area over the panel.
			Color prev = GUI.color;
			GUI.color = new Color(0f, 0f, 0f, 0.25f);
			GUI.DrawTexture(area, Texture2D.whiteTexture);

			float max = GraphMax;
			if (series.Count > 0 && max > 0f) {
				float barWidth = area.width / series.Length;
				for (int i = 0; i < series.Count; i++) {
					float value = series[i];
					float barHeight = Mathf.Clamp01(value / max) * area.height;
					GUI.color = BarColor(value);
					GUI.DrawTexture(new Rect(area.x + i * barWidth, area.yMax - barHeight, barWidth + 0.5f, barHeight), Texture2D.whiteTexture);
				}
			}

			GUI.color = prev;
		}

		protected static float ToMB(long bytes) => bytes / (1024f * 1024f);
	}

	[System.Serializable]
	public class FpsModule : ProfilerModule {
		[Space]
		[Tooltip("At or above this FPS bars use the good color.")]
		public float goodFPS = 60f;
		[Tooltip("At or above this FPS (but below good) bars use the caution color; below it, the critical color.")]
		public float cautionFPS = 30f;
		public Color goodColor = new Color(0.3f, 0.9f, 0.4f);
		public Color cautionColor = new Color(0.95f, 0.8f, 0.2f);
		public Color criticalColor = new Color(0.9f, 0.3f, 0.3f);

		private float smoothedDelta;
		private float current;

		public FpsModule() {
			color = Color.white;
			graphMax = 120f;
			updateInterval = 0f; // every frame
		}

		protected override string Value => $"{current:0} FPS";
		protected override string Stats => $"MIN {series.Min():0}   AVG {series.Avg():0}   MAX {series.Max():0}";

		protected override Color BarColor(float v) =>
			v >= goodFPS ? goodColor : v >= cautionFPS ? cautionColor : criticalColor;

		protected override void Sample(float dt) {
			// Seed on the first frame so we don't divide by a zero deltaTime.
			smoothedDelta = smoothedDelta <= 0f ? dt : smoothedDelta + (dt - smoothedDelta) * 0.1f;
			current = smoothedDelta > 0f ? 1f / smoothedDelta : 0f;
			series.Push(current);
		}
	}

	[System.Serializable]
	public class VramModule : ProfilerModule {
		private string valueText = "VRAM  --";
		private string breakdownText = "";

		public VramModule() {
			color = Color.cyan;
			graphMax = 0f; // auto
			updateInterval = 2f;
		}

		protected override string Value => valueText;
		protected override string Stats => breakdownText;

		protected override void Sample(float dt) {
			List<GameObject> rootObjects = new List<GameObject>();
			for (int i = 0; i < SceneManager.sceneCount; i++) {
				var scene = SceneManager.GetSceneAt(i);
				if (scene.isLoaded)
					rootObjects.AddRange(scene.GetRootGameObjects());
			}

			List<Renderer> renderers = new List<Renderer>();
			foreach (var root in rootObjects) {
				renderers.AddRange(root.GetComponentsInChildren<Renderer>(true));
			}

			HashSet<Texture> textures = new HashSet<Texture>();
			HashSet<RenderTexture> renderTextures = new HashSet<RenderTexture>();
			HashSet<Mesh> meshes = new HashSet<Mesh>();
			HashSet<Material> materials = new HashSet<Material>();
			HashSet<Shader> shaders = new HashSet<Shader>();

			foreach (var renderer in renderers) {
				if (renderer.sharedMaterials == null) continue;

				foreach (var mat in renderer.sharedMaterials) {
					if (mat == null) continue;

					materials.Add(mat);
					if (mat.shader != null) shaders.Add(mat.shader);

					foreach (var name in mat.GetTexturePropertyNames()) {
						var tex = mat.GetTexture(name);
						if (tex == null) continue;

						textures.Add(tex);
						if (tex is RenderTexture rt)
							renderTextures.Add(rt);
					}
				}

				if (renderer is SkinnedMeshRenderer smr && smr.sharedMesh != null)
					meshes.Add(smr.sharedMesh);
				else if (renderer is MeshRenderer && renderer.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null)
					meshes.Add(mf.sharedMesh);
			}

			long tex_ = SumRuntimeMemory(textures);
			long rt_ = SumRuntimeMemory(renderTextures);
			long mesh_ = SumRuntimeMemory(meshes);
			long mat_ = SumRuntimeMemory(materials);
			long shader_ = SumRuntimeMemory(shaders);
			long total = tex_ + rt_ + mesh_ + mat_ + shader_;

			float totalMB = ToMB(total);
			series.Push(totalMB);
			valueText = $"VRAM  {totalMB:F0} MB";
			breakdownText = string.Format(
				"Tex {0:F0}   RT {1:F0}   Mesh {2:F0}   Mat {3:F0}   Sh {4:F0}",
				ToMB(tex_), ToMB(rt_), ToMB(mesh_), ToMB(mat_), ToMB(shader_));
		}

		private static long SumRuntimeMemory<T>(HashSet<T> objects) where T : Object {
			long total = 0;
			foreach (var obj in objects)
				total += Profiler.GetRuntimeMemorySizeLong(obj);
			return total;
		}
	}

	[System.Serializable]
	public class RamModule : ProfilerModule {
		private string valueText = "RAM  --";
		private string breakdownText = "";

		public RamModule() {
			color = new Color(1f, 0.6f, 0.2f);
			graphMax = 0f; // auto
			updateInterval = 1f;
		}

		protected override string Value => valueText;
		protected override string Stats => breakdownText;

		protected override void Sample(float dt) {
			float allocMB = ToMB(Profiler.GetTotalAllocatedMemoryLong());
			float reservedMB = ToMB(Profiler.GetTotalReservedMemoryLong());
			float monoMB = ToMB(Profiler.GetMonoUsedSizeLong());

			series.Push(allocMB);
			valueText = $"RAM  {allocMB:F0} MB";
			breakdownText = $"Reserved {reservedMB:F0}   Mono {monoMB:F0}";
		}
	}

	// Fixed-size ring buffer of samples; indexer [0] is the oldest kept sample.
	public class GraphSeries {
		private readonly float[] values;
		private int index;
		private int count;

		public int Length => values.Length;
		public int Count => count;
		public float this[int i] => values[(index - count + i + values.Length) % values.Length];

		public GraphSeries(int capacity) {
			values = new float[Mathf.Max(1, capacity)];
		}

		public void Push(float v) {
			values[index] = v;
			index = (index + 1) % values.Length;
			if (count < values.Length) count++;
		}

		public float Min() {
			if (count == 0) return 0f;
			float m = float.MaxValue;
			for (int i = 0; i < count; i++) m = Mathf.Min(m, this[i]);
			return m;
		}

		public float Max() {
			float m = 0f;
			for (int i = 0; i < count; i++) m = Mathf.Max(m, this[i]);
			return m;
		}

		public float Avg() {
			if (count == 0) return 0f;
			float sum = 0f;
			for (int i = 0; i < count; i++) sum += this[i];
			return sum / count;
		}
	}
}
