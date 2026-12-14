using TMPro;
using UnityEngine;

namespace KitchenCardsManager;

public sealed class LocalizedTextStyle : MonoBehaviour
{
	private TMP_Text _text;

	private Material _originalMaterial;

	private Material _localizedMaterial;

	private Material _targetMaterial;

	internal TMP_FontAsset OriginalFont { get; private set; }

	internal void Initialise(TMP_Text text)
	{
		if (!(_text != null))
		{
			_text = text;
			OriginalFont = text.font;
			_originalMaterial = text.fontSharedMaterial;
		}
	}

	internal void Apply(TMP_FontAsset font, bool localized)
	{
		if (!(_text == null) && !(font == null))
		{
			Material material = (localized ? GetLocalizedMaterial(font) : _originalMaterial);
			bool flag = false;
			if (_text.font != font)
			{
				_text.font = font;
				flag = true;
			}
			if (material != null && _text.fontSharedMaterial != material)
			{
				_text.fontSharedMaterial = material;
				flag = true;
			}
			if (flag)
			{
				_text.UpdateMeshPadding();
				_text.havePropertiesChanged = true;
			}
		}
	}

	private Material GetLocalizedMaterial(TMP_FontAsset font)
	{
		Material material = font.material;
		if (material == null || _originalMaterial == null)
		{
			return material;
		}
		if (_localizedMaterial != null && _targetMaterial == material && _localizedMaterial.mainTexture == material.mainTexture)
		{
			return _localizedMaterial;
		}
		ReleaseMaterial();
		_targetMaterial = material;
		_localizedMaterial = new Material(material)
		{
			name = "Cards Manager localized " + material.name,
			hideFlags = HideFlags.HideAndDontSave
		};
		TMP_MaterialManager.CopyMaterialPresetProperties(_originalMaterial, _localizedMaterial);
		return _localizedMaterial;
	}

	private void ReleaseMaterial()
	{
		if (_localizedMaterial != null)
		{
			Object.Destroy(_localizedMaterial);
		}
		_localizedMaterial = null;
		_targetMaterial = null;
	}

	private void OnDestroy()
	{
		ReleaseMaterial();
	}
}
