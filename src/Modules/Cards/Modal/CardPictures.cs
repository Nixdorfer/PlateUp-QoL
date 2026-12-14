using System;
using System.Collections.Generic;
using Kitchen;
using Kitchen.Modules;
using KitchenData;
using TMPro;
using UnityEngine;

namespace PlateUpQoL.Cards;

/// <summary>
/// Pictures for the cards window. Dishes use the game's dish icon snapshot (the same picture the game's
/// own dish grids use); dishes without an icon prefab use a snapshot of the dish's first menu item.
/// Other cards are rendered as the game's 3D card face (title, icon and description) with the snapshot
/// camera, one card at a time, and cached per card. The card face text comes from the card data, which
/// the game localises when it loads; it does not change when the language is switched mid-game, so the
/// pictures are not cached per language.
/// </summary>
internal static class CardPictures
{
	internal enum Result
	{
		Ready,
		Pending,
		Failed
	}

	private static readonly Dictionary<long, Texture2D> Cache = new Dictionary<long, Texture2D>();

	/// <summary>Greyscale copies for disabled cards (see <see cref="CardGreyscale" />), per picture.</summary>
	private static readonly Dictionary<long, Texture2D> GreyCache = new Dictionary<long, Texture2D>();

	/// <summary>Kind hue kept in colour by the last greyscale card face (-1: none), for the self-test.</summary>
	internal static float LastKeptHue { get; private set; } = -1f;

	internal static int GreyCount { get; private set; }

	private static readonly int NightFade = Shader.PropertyToID("_NightFade");

	private static readonly Vector3 RenderPosition = new Vector3(0f, -4000f, 0f);

	private static UnlockCardElement _element;

	private static int _elementFrame;

	private static bool _elementUnavailable;

	private static int _elementAttempts;

	internal static int RenderedCount { get; private set; }

	/// <summary>Dishes whose picture came from their menu item because they have no icon prefab.</summary>
	internal static int MenuItemFallbackCount { get; private set; }

	internal static string LastError { get; private set; } = "";

	private static long Key(int id, bool face)
	{
		return ((long)id << 1) | (face ? 1L : 0L);
	}

	/// <summary>The prefab to snapshot for a dish: its icon, else the item served for its first menu entry.</summary>
	private static GameObject DishPicturePrefab(Dish dish, out bool fallback)
	{
		fallback = false;
		if (dish.IconPrefab != null)
		{
			return dish.IconPrefab;
		}
		if (dish.UnlocksMenuItems == null)
		{
			return null;
		}
		foreach (Dish.MenuItem menuItem in dish.UnlocksMenuItems)
		{
			if (menuItem.Item != null && menuItem.Item.Prefab != null)
			{
				fallback = true;
				return menuItem.Item.Prefab;
			}
		}
		return null;
	}

	internal static Result TryGet(Unlock unlock, out Texture2D texture, out bool isCardFace)
	{
		texture = null;
		isCardFace = false;
		if (unlock == null)
		{
			return Result.Failed;
		}
		GameObject dishPrefab = null;
		bool fallback = false;
		if (unlock is Dish dish)
		{
			try
			{
				dishPrefab = DishPicturePrefab(dish, out fallback);
			}
			catch (Exception ex0)
			{
				LastError = ex0.Message;
			}
		}
		if (dishPrefab != null)
		{
			long key = Key(unlock.ID, face: false);
			if (Cache.TryGetValue(key, out texture) && texture != null)
			{
				return Result.Ready;
			}
			try
			{
				texture = PrefabSnapshot.GetSnapshot(dishPrefab);
			}
			catch (Exception ex)
			{
				LastError = ex.Message;
				texture = null;
			}
			if (texture != null)
			{
				Cache[key] = texture;
				RenderedCount++;
				if (fallback)
				{
					MenuItemFallbackCount++;
				}
				return Result.Ready;
			}
		}
		isCardFace = true;
		long key2 = Key(unlock.ID, face: true);
		if (Cache.TryGetValue(key2, out texture) && texture != null)
		{
			return Result.Ready;
		}
		if (!EnsureElement())
		{
			return _elementUnavailable ? Result.Failed : Result.Pending;
		}
		if (Time.frameCount - _elementFrame < 2)
		{
			// Give the fresh card element a frame to run Awake/Start (fonts, materials) first.
			return Result.Pending;
		}
		try
		{
			texture = RenderFace(unlock);
		}
		catch (Exception ex2)
		{
			LastError = ex2.Message;
			CardsModule.LogWarning("Could not render card picture for " + unlock.ID + ": " + ex2.Message);
			texture = null;
		}
		if (texture == null)
		{
			return Result.Failed;
		}
		Cache[key2] = texture;
		RenderedCount++;
		return Result.Ready;
	}

	/// <summary>
	/// Greyscale copy of a card's picture for its disabled state. On a card face the kind colour (frame
	/// and title outline) stays; <paramref name="fallbackHue" /> (the card's kind colour) is used when
	/// the frame colour cannot be read from the picture. Icons become fully grey. Cached per picture.
	/// </summary>
	internal static Texture2D Grey(Unlock unlock, Texture2D source, bool isCardFace, float fallbackHue)
	{
		if (unlock == null || source == null)
		{
			return null;
		}
		long key = Key(unlock.ID, isCardFace);
		if (GreyCache.TryGetValue(key, out var cached) && cached != null)
		{
			return cached;
		}
		int width = source.width;
		int height = source.height;
		Color32[] pixels = ReadPixels(source);
		if (pixels == null || pixels.Length != width * height)
		{
			return null;
		}
		byte[] rgba = new byte[pixels.Length * 4];
		for (int i = 0; i < pixels.Length; i++)
		{
			rgba[i * 4] = pixels[i].r;
			rgba[i * 4 + 1] = pixels[i].g;
			rgba[i * 4 + 2] = pixels[i].b;
			rgba[i * 4 + 3] = pixels[i].a;
		}
		float hue = -1f;
		if (isCardFace)
		{
			hue = CardGreyscale.FrameHue(rgba, width, height);
			if (hue < 0f)
			{
				hue = fallbackHue;
			}
			LastKeptHue = hue;
		}
		byte[] grey = CardGreyscale.Greyscale(rgba, hue);
		for (int j = 0; j < pixels.Length; j++)
		{
			pixels[j] = new Color32(grey[j * 4], grey[j * 4 + 1], grey[j * 4 + 2], grey[j * 4 + 3]);
		}
		Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false)
		{
			name = "Cards Manager grey " + unlock.ID,
			filterMode = source.filterMode,
			wrapMode = TextureWrapMode.Clamp
		};
		texture.SetPixels32(pixels);
		texture.Apply(updateMipmaps: false);
		GreyCache[key] = texture;
		GreyCount++;
		return texture;
	}

	/// <summary>Pixels of a picture; textures that are not CPU-readable are copied through a render texture.</summary>
	private static Color32[] ReadPixels(Texture2D source)
	{
		try
		{
			if (source.isReadable)
			{
				return source.GetPixels32();
			}
		}
		catch (Exception)
		{
		}
		RenderTexture previous = RenderTexture.active;
		RenderTexture rt = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
		Texture2D copy = null;
		try
		{
			Graphics.Blit(source, rt);
			RenderTexture.active = rt;
			copy = new Texture2D(source.width, source.height, TextureFormat.RGBA32, mipChain: false);
			copy.ReadPixels(new Rect(0f, 0f, source.width, source.height), 0, 0);
			copy.Apply(updateMipmaps: false);
			return copy.GetPixels32();
		}
		finally
		{
			RenderTexture.active = previous;
			RenderTexture.ReleaseTemporary(rt);
			if (copy != null)
			{
				UnityEngine.Object.Destroy(copy);
			}
		}
	}

	/// <summary>Starts preparing the card element so pictures can be rendered from the next frames on.</summary>
	internal static void Prepare()
	{
		EnsureElement();
	}

	private static bool EnsureElement()
	{
		if (_element != null)
		{
			return true;
		}
		if (_elementUnavailable)
		{
			return false;
		}
		UnlockCardElement prefab = null;
		try
		{
			prefab = ModuleDirectory.Main?.GetPrefab<CardScrollerElement>()?.Card;
		}
		catch (Exception ex)
		{
			LastError = ex.Message;
		}
		if (prefab == null)
		{
			if (++_elementAttempts > 300)
			{
				_elementUnavailable = true;
				LastError = "card element prefab not found";
				CardsModule.LogWarning("Card element prefab not found; the cards window will show colour swatches instead of card pictures.");
			}
			return false;
		}
		_element = UnityEngine.Object.Instantiate(prefab);
		_element.name = "Cards Manager picture card";
		UnityEngine.Object.DontDestroyOnLoad(_element.gameObject);
		_element.transform.position = RenderPosition;
		_element.transform.rotation = Quaternion.identity;
		_element.transform.localScale = Vector3.one;
		_element.gameObject.SetActive(value: true);
		_elementFrame = Time.frameCount;
		return true;
	}

	private static Texture2D RenderFace(Unlock unlock)
	{
		Transform transform = _element.transform;
		transform.position = RenderPosition;
		transform.rotation = Quaternion.identity;
		_element.SetUnlock((ICard)unlock);
		TMP_Text[] texts = _element.GetComponentsInChildren<TMP_Text>(includeInactive: false);
		foreach (TMP_Text text in texts)
		{
			text.ForceMeshUpdate();
		}
		Orient(transform);
		if (!FaceBounds(out Bounds bounds))
		{
			LastError = "card has no visible renderers";
			return null;
		}
		// A little room around the card so its edges (and the stat rows at the bottom) are never cut.
		float width = bounds.size.x * 1.06f;
		float height = bounds.size.z * 1.06f;
		if (width < 0.001f || height < 0.001f)
		{
			LastError = "card bounds are empty";
			return null;
		}
		int pixelHeight = 320;
		int pixelWidth = Mathf.Clamp(Mathf.RoundToInt(pixelHeight * width / height), 32, 640);
		Vector3 offset = transform.position - bounds.center;
		float fade = Shader.GetGlobalFloat(NightFade);
		Shader.SetGlobalFloat(NightFade, 0f);
		try
		{
			return Snapshot.RenderToTexture(pixelWidth, pixelHeight, _element.gameObject, width * 0.5f, height * 0.5f, -10f, 10f, offset).Snapshot;
		}
		finally
		{
			Shader.SetGlobalFloat(NightFade, fade);
		}
	}

	/// <summary>
	/// Bounds of everything drawn for the card: the card body plus its texts, icons and stat rows (the
	/// body renderer alone is smaller than what is printed on it). Renderers far away from the card body
	/// (effects, stray children) are ignored so they cannot shrink the picture.
	/// </summary>
	private static bool FaceBounds(out Bounds bounds)
	{
		bounds = default(Bounds);
		bool any = false;
		Bounds body = default(Bounds);
		bool hasBody = _element.Card != null && _element.Card.enabled;
		if (hasBody)
		{
			body = _element.Card.bounds;
			bounds = body;
			any = true;
		}
		Bounds limit = body;
		if (hasBody)
		{
			limit.Expand(new Vector3(body.size.x, 2f, body.size.z));
		}
		foreach (Renderer renderer in _element.GetComponentsInChildren<Renderer>(includeInactive: false))
		{
			if (renderer == null || !renderer.enabled || renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
			{
				continue;
			}
			Bounds b = renderer.bounds;
			if (b.size.sqrMagnitude < 1E-08f)
			{
				continue;
			}
			if (hasBody && !limit.Intersects(b))
			{
				continue;
			}
			if (any)
			{
				bounds.Encapsulate(b);
			}
			else
			{
				bounds = b;
				any = true;
			}
		}
		if (hasBody)
		{
			// Keep the result within the sanity limit (a big child must not blow the picture up).
			Vector3 lo = Vector3.Max(bounds.min, limit.min);
			Vector3 hi = Vector3.Min(bounds.max, limit.max);
			bounds.SetMinMax(lo, hi);
		}
		return any && bounds.size.x > 0.001f && bounds.size.z > 0.001f;
	}

	/// <summary>
	/// The snapshot camera looks straight down with +Z as "up". Turn the card so its title text faces
	/// that camera and reads upright, whatever orientation the prefab was authored in.
	/// </summary>
	private static void Orient(Transform root)
	{
		Transform title = ((_element.Title != null) ? _element.Title.transform : null);
		if (title == null)
		{
			return;
		}
		root.rotation = Quaternion.FromToRotation(title.forward, Vector3.down) * root.rotation;
		Vector3 up = title.up;
		up.y = 0f;
		if (up.sqrMagnitude < 0.0001f)
		{
			return;
		}
		up.Normalize();
		if (Vector3.Dot(up, Vector3.forward) < -0.999f)
		{
			root.rotation = Quaternion.AngleAxis(180f, Vector3.up) * root.rotation;
		}
		else
		{
			root.rotation = Quaternion.FromToRotation(up, Vector3.forward) * root.rotation;
		}
	}
}
