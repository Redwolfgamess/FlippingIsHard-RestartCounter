using System;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RestartCounter;

internal sealed class GameOverlay
{
    private GameObject root;
    private Canvas canvas;
    private TextMeshProUGUI label;

    private void Create()
    {
        GameObject newRoot = null;
        GameObject textObject = null;
        try
        {
            newRoot = new GameObject("Restart Counter Canvas", new Il2CppSystem.Type[] {
                Il2CppType.Of<RectTransform>(), Il2CppType.Of<Canvas>()
            });
            var newCanvas = newRoot.GetComponent<Canvas>();
            newCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            newCanvas.sortingOrder = 32000;
            newCanvas.scaleFactor = Math.Max(0.5f, Screen.height / 1080f);
            textObject = new GameObject("Restart Counter", new Il2CppSystem.Type[] {
                Il2CppType.Of<RectTransform>(), Il2CppType.Of<CanvasRenderer>(),
                Il2CppType.Of<TextMeshProUGUI>()
            });
            var rect = textObject.GetComponent<RectTransform>();
            rect.SetParent(newRoot.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(900f, 120f);
            rect.anchoredPosition = new Vector2(0f, -12f);
            var newLabel = textObject.GetComponent<TextMeshProUGUI>();
            newLabel.alignment = TextAlignmentOptions.Center;
            newLabel.color = Color.white;
            newLabel.raycastTarget = false;
            newLabel.enableAutoSizing = false;
            // Keep the canvas across scene changes; Dispose removes it when the plugin shuts down.
            Object.DontDestroyOnLoad(newRoot);
            root = newRoot;
            canvas = newCanvas;
            label = newLabel;
        }
        catch
        {
            if (textObject != null) Object.Destroy(textObject);
            if (newRoot != null) Object.Destroy(newRoot);
            throw;
        }
    }

    public void Set(bool visible, string text, TextMeshProUGUI source)
    {
        if (!visible)
        {
            if (root != null && root.activeSelf) root.SetActive(false);
            return;
        }
        if (root == null || canvas == null || label == null)
        {
            if (root != null) Object.Destroy(root);
            Create();
        }
        if (source != null)
        {
            // Reuse the timer's font and canvas scale to match the game's UI at each resolution.
            if (source.font != null && label.font != source.font) label.font = source.font;
            if (source.fontSharedMaterial != null && label.fontSharedMaterial != source.fontSharedMaterial)
                label.fontSharedMaterial = source.fontSharedMaterial;
            if (source.fontSize > 0 && label.fontSize != source.fontSize) label.fontSize = source.fontSize;
            if (label.fontStyle != source.fontStyle) label.fontStyle = source.fontStyle;
            if (label.characterSpacing != source.characterSpacing) label.characterSpacing = source.characterSpacing;
            if (source.canvas != null && source.canvas.scaleFactor > 0)
                canvas.scaleFactor = source.canvas.scaleFactor;
        }
        else if (label.font == null)
        {
            label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = 36f;
        }
        if (label.text != text) label.text = text;
        if (!root.activeSelf) root.SetActive(true);
    }

    public void Dispose()
    {
        if (root != null) Object.Destroy(root);
        root = null;
        canvas = null;
        label = null;
    }
}
