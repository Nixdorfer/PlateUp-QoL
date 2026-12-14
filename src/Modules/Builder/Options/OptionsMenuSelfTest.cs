using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Controllers;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
using PreferenceSystem.Menus;
using RestaurantFreeBuild.Pointer;
using TMPro;
using UnityEngine;

namespace RestaurantFreeBuild.Options;

/// <summary>
/// Self-test of the REAL options menu: opens the pause menu for the local player, goes to
/// PreferenceSystem → this mod, then presses every page button and the Back button like a player.
/// Each page (top + sub-pages) is rendered offscreen (scene camera + UI camera) to
/// <c>menu-&lt;lang&gt;-&lt;page&gt;-&lt;w&gt;x&lt;h&gt;.png</c>, in Chinese, English, Russian and German
/// (game language switched with ReLocalise). Checks per page: it opens, every element and every
/// text stays inside the view (nothing cut off), labels / option boxes / buttons keep the normal
/// font size (TMP auto-size did not shrink them; baseline = the vanilla options menu's label,
/// option box and button; every value of an option box is measured, not only the shown one),
/// description lines all at their full size, the Back button is there and visible and returns to
/// the top page.
/// </summary>
internal static class OptionsMenuSelfTest
{
	private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	/// <summary>Font sizes may differ by rounding only.</summary>
	private const float FontTolerance = 0.05f;

	private static PlayerPauseView View;

	public static IEnumerator Run()
	{
		SelfTest.Line("PHASE options menu pages (real pause menu, offscreen shots)");
		Type top = PointerOptions.TopMenuType();
		View = FindView();
		int player = LocalPlayer();
		if (top == null || View == null || player == 0)
		{
			SelfTest.Check("options.pages.ingame.opened", ok: false, "top=" + (top?.Name ?? "null") + " view=" + (View != null) + " player=" + player);
			yield break;
		}
		Locale previous = Localisation.CurrentLocale;
		string res = Screen.width + "x" + Screen.height;
		string openError = null;
		try
		{
			Call("CreateForPlayer", player);
			Call("SetPlayer", player);
		}
		catch (Exception ex)
		{
			openError = ex.GetType().Name + ": " + (ex.InnerException?.Message ?? ex.Message);
		}
		yield return Frames(3);
		SelfTest.Check("options.pages.ingame.opened", openError == null && Current() == typeof(MainMenu), "menu=" + (Current()?.Name ?? "null") + " player=" + player + " res=" + res + (openError != null ? " error=" + openError : ""));
		if (openError != null)
		{
			yield break;
		}
		try
		{
			foreach (Locale locale in new[] { Locale.ChineseSimplified, Locale.English, Locale.Russian, Locale.German })
			{
				string lang = locale == Locale.ChineseSimplified ? "zh" : locale == Locale.Russian ? "ru" : locale == Locale.German ? "de" : "en";
				SetLocale(locale);
				yield return Frames(2);
				// Vanilla options menu = the normal font size of labels, option boxes and buttons.
				SetMenu(typeof(OptionsMenu<MenuAction>));
				yield return Frames(3);
				List<FontSample> vanilla = Sizes(allValues: false);
				Dictionary<string, float> normal = vanilla.GroupBy(v => v.Kind).ToDictionary(g => g.Key, g => g.Max(v => v.Size));
				SelfTest.Line("INFO " + lang + " vanilla options menu font sizes " + string.Join(" ", normal.Select(kv => kv.Key + "=" + kv.Value.ToString("0.00"))) + " (" + string.Join(" ", vanilla.Select(v => v.Kind + "=" + v.Size.ToString("0.00"))) + ")");
				// PreferenceSystem's list → this mod's button (it may sit on another list page: then open it directly).
				SetMenu(typeof(PreferenceSystemMenu<MenuAction>));
				yield return Frames(3);
				string name = PointerL10n.T("menuName");
				bool viaButton = Click(name);
				yield return Frames(3);
				if (Current() != top)
				{
					SetMenu(top);
					yield return Frames(3);
				}
				SelfTest.Check("options.pages.ingame." + lang + ".top.opens", Current() == top, "via " + (viaButton ? "mod-list button '" + name + "'" : "direct open") + " menu=" + Current()?.Name);
				yield return Page(lang, "top", res, normal);
				foreach (OptionPage page in OptionLayout.Pages)
				{
					string label = PointerL10n.T(page.ButtonKey);
					bool clicked = Click(label);
					yield return Frames(3);
					Type now = Current();
					bool opened = clicked && now != null && now != top && now.Name.EndsWith("_" + page.Id);
					SelfTest.Check("options.pages.ingame." + lang + "." + page.Id + ".button-opens", opened, "button '" + label + "' clicked=" + clicked + " menu=" + now?.Name);
					if (!opened)
					{
						continue;
					}
					yield return Page(lang, page.Id, res, normal);
					bool back = Click(BackText());
					yield return Frames(3);
					SelfTest.Check("options.pages.ingame." + lang + "." + page.Id + ".back-returns", back && Current() == top, "clicked=" + back + " menu=" + Current()?.Name);
				}
			}
		}
		finally
		{
			SetLocale(previous);
			try
			{
				View.Hide();
			}
			catch (Exception ex)
			{
				SelfTest.Line("WARN pause menu hide failed: " + ex.Message);
			}
		}
		yield return Frames(3);
		SelfTest.Check("options.pages.ingame.closed", View == null || !View.Container.activeSelf, "container active=" + (View != null && View.Container.activeSelf));
	}

	/// <summary>Shot + checks of the page that is open now.</summary>
	private static IEnumerator Page(string lang, string page, string res, Dictionary<string, float> normal)
	{
		yield return Frames(2);
		string prefix = "options.pages.ingame." + lang + "." + page;
		string file = "menu-" + lang + "-" + page + "-" + res;
		bool shot = Render(Path.Combine(SelfTest.Folder, file + ".png"), out string cams);
		SelfTest.Line("SHOT " + file + " offscreen=" + shot + " cameras=" + cams);
		// Nothing cut off: every element box and every rendered text inside the view.
		Camera cam = MenuCamera();
		List<string> outside = new List<string>();
		float minY = 1f;
		float maxY = 0f;
		foreach (Element e in Elements())
		{
			Bounds b = e.BoundingBox;
			Transform parent = e.transform.parent;
			if (parent == null || b.size == Vector3.zero)
			{
				continue;
			}
			Rect r = ViewRect(cam, parent.TransformPoint(b.min), parent.TransformPoint(b.max));
			minY = Mathf.Min(minY, r.yMin);
			maxY = Mathf.Max(maxY, r.yMax);
			if (!Inside(r))
			{
				outside.Add(e.GetType().Name + " '" + TextOf(e) + "' " + Fmt(r));
			}
			foreach (TMP_Text t in e.GetComponentsInChildren<TMP_Text>(includeInactive: false))
			{
				if (string.IsNullOrEmpty(t.text))
				{
					continue;
				}
				Bounds tb = t.textBounds;
				Rect tr = ViewRect(cam, t.transform.TransformPoint(tb.min), t.transform.TransformPoint(tb.max));
				if (tb.size != Vector3.zero && !Inside(tr))
				{
					outside.Add("text '" + t.text + "' " + Fmt(tr));
				}
			}
		}
		int count = Elements().Count;
		SelfTest.Check(prefix + ".fits", cam != null && count > 0 && outside.Count == 0, "elements=" + count + " view y " + minY.ToString("0.00") + ".." + maxY.ToString("0.00") + " (height " + (maxY - minY).ToString("0.00") + ") camera=" + cam?.name + (outside.Count > 0 ? " outside: " + string.Join("; ", outside) : ""));
		// Normal font: labels, option boxes (every value) and buttons as large as the vanilla options
		// menu's; descriptions (no vanilla counterpart) all two lines at one common size per language.
		List<FontSample> sizes = Sizes(allValues: true);
		FontSample firstInfo = sizes.FirstOrDefault(s => s.Kind == "info");
		if (firstInfo.Kind != null && !InfoSize.ContainsKey(lang))
		{
			InfoSize[lang] = firstInfo.Size;
		}
		float info = InfoSize.TryGetValue(lang, out float i0) ? i0 : 0f;
		bool Smaller(FontSample s)
		{
			if (s.Kind == "info")
			{
				return s.Lines != OptionLayout.MaxInfoLines || Mathf.Abs(s.Size - info) > FontTolerance;
			}
			return normal.TryGetValue(s.Kind, out float n) && s.Size < n - FontTolerance;
		}
		List<string> small = sizes.Where(Smaller).Select(s => s.Kind + " '" + s.Text.Replace("\n", "/") + "' " + s.Size.ToString("0.00") + (s.Kind == "info" ? " (" + s.Lines + " lines, info size " + info.ToString("0.00") + ")" : " (vanilla " + normal[s.Kind].ToString("0.00") + ")")).ToList();
		SelfTest.Check(prefix + ".normal-font", sizes.Count > 0 && small.Count == 0, "vanilla " + string.Join(" ", normal.Select(kv => kv.Key + "=" + kv.Value.ToString("0.00"))) + " info(2 lines)=" + info.ToString("0.00") + " | page " + string.Join(" ", sizes.GroupBy(s => s.Kind + "=" + s.Size.ToString("0.00")).Select(g => g.Key + "x" + g.Count())) + (small.Count > 0 ? " SMALLER: " + string.Join("; ", small) : ""));
		// Back button present and visible.
		ButtonElement back = Buttons().FirstOrDefault(b => b.GetCurrentLabel() == BackText());
		Rect backRect = default(Rect);
		bool backVisible = false;
		if (back != null && cam != null)
		{
			Bounds bb = back.BoundingBox;
			backRect = ViewRect(cam, back.transform.parent.TransformPoint(bb.min), back.transform.parent.TransformPoint(bb.max));
			backVisible = back.gameObject.activeInHierarchy && Inside(backRect);
		}
		SelfTest.Check(prefix + ".back-visible", backVisible, back == null ? "no '" + BackText() + "' button" : "'" + BackText() + "' " + Fmt(backRect));
	}

	private struct FontSample
	{
		public string Kind;

		public string Text;

		public float Size;

		public float Max;

		public bool Shrunk;

		public int Lines;
	}

	/// <summary>Size of a (two-line) description per language, from the first page seen.</summary>
	private static readonly Dictionary<string, float> InfoSize = new Dictionary<string, float>();

	/// <summary>
	/// Font size of every text of the open menu, after TMP laid it out (auto-size included). With
	/// <paramref name="allValues"/> every value of an option box is put into its text once (then the
	/// shown value is put back), since only the current value is on screen.
	/// </summary>
	private static List<FontSample> Sizes(bool allValues)
	{
		List<FontSample> list = new List<FontSample>();
		foreach (Element e in Elements())
		{
			string kind = e is ButtonElement ? "button" : e is SelectElement ? "select" : e is InfoBoxElement ? "info" : e is LabelElement ? "label" : null;
			if (kind == null)
			{
				continue;
			}
			foreach (TMP_Text t in e.GetComponentsInChildren<TMP_Text>(includeInactive: false))
			{
				if (string.IsNullOrEmpty(t.text))
				{
					continue;
				}
				List<string> texts = new List<string> { t.text };
				if (allValues && e is SelectElement select && select.Options != null)
				{
					texts.AddRange(select.Options.Where(o => !string.IsNullOrEmpty(o) && o != t.text));
				}
				string shown = t.text;
				foreach (string text in texts)
				{
					t.text = text;
					t.ForceMeshUpdate();
					list.Add(new FontSample
					{
						Kind = kind,
						Text = text,
						Size = t.fontSize,
						Max = t.enableAutoSizing ? t.fontSizeMax : t.fontSize,
						Shrunk = t.enableAutoSizing && t.fontSize < t.fontSizeMax - FontTolerance,
						Lines = t.textInfo?.lineCount ?? 0
					});
				}
				if (t.text != shown)
				{
					t.text = shown;
					t.ForceMeshUpdate();
				}
			}
		}
		return list;
	}

	private static bool Inside(Rect r)
	{
		const float eps = 0.002f;
		return r.xMin >= -eps && r.yMin >= -eps && r.xMax <= 1f + eps && r.yMax <= 1f + eps;
	}

	private static string Fmt(Rect r)
	{
		return "x " + r.xMin.ToString("0.00") + ".." + r.xMax.ToString("0.00") + " y " + r.yMin.ToString("0.00") + ".." + r.yMax.ToString("0.00");
	}

	private static Rect ViewRect(Camera cam, Vector3 a, Vector3 b)
	{
		if (cam == null)
		{
			return default(Rect);
		}
		Vector3 p = cam.WorldToViewportPoint(a);
		Vector3 q = cam.WorldToViewportPoint(b);
		return Rect.MinMaxRect(Mathf.Min(p.x, q.x), Mathf.Min(p.y, q.y), Mathf.Max(p.x, q.x), Mathf.Max(p.y, q.y));
	}

	private static string TextOf(Element e)
	{
		return e.GetComponentInChildren<TMP_Text>()?.text ?? "";
	}

	/// <summary>Camera that draws the pause menu (its UI camera when that one sees the menu's layer).</summary>
	private static Camera MenuCamera()
	{
		int layer = View.ButtonContainer != null ? View.ButtonContainer.gameObject.layer : View.gameObject.layer;
		if (View.UICamera != null && (View.UICamera.cullingMask & (1 << layer)) != 0)
		{
			return View.UICamera;
		}
		return Camera.allCameras.Where(c => c.targetTexture == null && (c.cullingMask & (1 << layer)) != 0).OrderByDescending(c => c.depth).FirstOrDefault() ?? Camera.main;
	}

	/// <summary>Renders every screen camera in depth order into one texture (what the window would show).</summary>
	private static bool Render(string path, out string cams)
	{
		int w = Mathf.Max(640, Screen.width);
		int h = Mathf.Max(360, Screen.height);
		List<Camera> list = Camera.allCameras.Where(c => c != null && c.enabled && c.targetTexture == null).OrderBy(c => c.depth).ToList();
		cams = string.Join(",", list.Select(c => c.name + "@" + c.depth));
		if (list.Count == 0)
		{
			return false;
		}
		RenderTexture rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
		Texture2D tex = null;
		try
		{
			foreach (Camera c in list)
			{
				c.targetTexture = rt;
				try
				{
					c.Render();
				}
				finally
				{
					c.targetTexture = null;
				}
			}
			RenderTexture.active = rt;
			tex = new Texture2D(w, h, TextureFormat.RGB24, mipChain: false);
			tex.ReadPixels(new Rect(0f, 0f, w, h), 0, 0);
			tex.Apply();
			RenderTexture.active = null;
			File.WriteAllBytes(path, tex.EncodeToPNG());
			return true;
		}
		catch (Exception ex)
		{
			SelfTest.Line("WARN menu render failed: " + ex.Message);
			return false;
		}
		finally
		{
			RenderTexture.active = null;
			RenderTexture.ReleaseTemporary(rt);
			if (tex != null)
			{
				UnityEngine.Object.Destroy(tex);
			}
		}
	}

	private static string BackText()
	{
		// GameData.Main.GlobalLocalisation["MENU_BACK_SETTINGS"] (by reflection: the type needs Sirenix to compile against).
		try
		{
			object loc = typeof(GameData).GetProperty("GlobalLocalisation", Members)?.GetValue(GameData.Main) ?? typeof(GameData).GetField("GlobalLocalisation", Members)?.GetValue(GameData.Main);
			return loc?.GetType().GetProperty("Item", new[] { typeof(string) })?.GetValue(loc, new object[] { "MENU_BACK_SETTINGS" }) as string ?? "";
		}
		catch
		{
			return "";
		}
	}

	/// <summary>Elements of the open menu (module list order).</summary>
	private static List<Element> Elements()
	{
		List<Element> list = new List<Element>();
		if (View == null || !(typeof(LocalMenuView<MenuAction>).GetField("ModuleList", Members)?.GetValue(View) is ModuleList modules))
		{
			return list;
		}
		foreach (ModuleInstance m in modules.Modules)
		{
			if (m.Module is Element e && e != null && e.gameObject.activeInHierarchy)
			{
				list.Add(e);
			}
		}
		return list;
	}

	private static IEnumerable<ButtonElement> Buttons()
	{
		return Elements().OfType<ButtonElement>();
	}

	/// <summary>Presses the button with this label like a player (menu select).</summary>
	private static bool Click(string label)
	{
		ButtonElement b = Buttons().FirstOrDefault(x => x.GetCurrentLabel() == label);
		if (b == null)
		{
			return false;
		}
		return b.HandleInteraction(new InputState { MenuSelect = ButtonState.Pressed });
	}

	private static Type Current()
	{
		if (View == null || !(typeof(LocalMenuView<MenuAction>).GetField("ActiveMenuStack", Members)?.GetValue(View) is Stack<Type> stack) || stack.Count == 0)
		{
			return null;
		}
		return stack.Peek();
	}

	private static void SetMenu(Type type)
	{
		typeof(PlayerPauseView).GetMethod("SetMenu", Members, null, new[] { typeof(Type), typeof(bool), typeof(bool) }, null)?.Invoke(View, new object[] { type, false, false });
	}

	private static void Call(string method, int player)
	{
		MethodInfo m = typeof(LocalMenuView<MenuAction>).GetMethod(method, Members, null, new[] { typeof(int) }, null) ?? throw new MissingMethodException(method);
		m.Invoke(View, new object[] { player });
	}

	private static PlayerPauseView FindView()
	{
		return Resources.FindObjectsOfTypeAll<PlayerPauseView>().FirstOrDefault(v => v != null && v.gameObject.scene.IsValid() && v.gameObject.activeInHierarchy);
	}

	private static int LocalPlayer()
	{
		try
		{
			return Players.Main?.All().Where(p => p.IsLocalUser).Select(p => p.ID).FirstOrDefault() ?? 0;
		}
		catch
		{
			return 0;
		}
	}

	private static void SetLocale(Locale locale)
	{
		try
		{
			Localisation.CurrentLocale = locale;
			GameData.Main?.ReLocalise(locale);
			PointerOptions.RefreshLanguage();
			SelfTest.Line("INFO game language -> " + locale + " (mod language " + PointerL10n.Current + ")");
		}
		catch (Exception ex)
		{
			SelfTest.Line("INFO language switch failed: " + ex.Message);
		}
	}

	private static IEnumerator Frames(int n)
	{
		for (int i = 0; i < n; i++)
		{
			yield return null;
		}
		yield return new WaitForSecondsRealtime(0.2f);
	}
}
