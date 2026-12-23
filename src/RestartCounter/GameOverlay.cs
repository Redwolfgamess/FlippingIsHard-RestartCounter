using System;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RestartCounter;

/// <summary>Owns the optional Unity canvas and its counter and header labels.</summary>
internal sealed class GameOverlay
{
    private GameObject root;
    private Canvas canvas;
    private TextMeshProUGUI label;
    private TextMeshProUGUI headerLabel;
    private RectTransform labelRect;
    private RectTransform headerRect;

    private void Create()
    {
        GameObject newRoot = null;
        try
        {
            newRoot = new GameObject("Restart Counter Canvas", new Il2CppSystem.Type[] {
                Il2CppType.Of<RectTransform>(), Il2CppType.Of<Canvas>()
            });
            var newCanvas = newRoot.GetComponent<Canvas>();
            newCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            newCanvas.sortingOrder = 32000;
            newCanvas.scaleFactor = Math.Max(0.5f, Screen.height / 1080f);
            var newLabel = CreateLabel(newRoot, "Restart Counter", out var newLabelRect);
            var newHeader = CreateLabel(newRoot, "Restart Counter Header", out var newHeaderRect);
            // Keep the canvas across scene changes; Dispose removes it when the plugin shuts down.
            Object.DontDestroyOnLoad(newRoot);
            root = newRoot;
            canvas = newCanvas;
            label = newLabel;
            headerLabel = newHeader;
            labelRect = newLabelRect;
            headerRect = newHeaderRect;
        }
        catch
        {
            if (newRoot != null) Object.Destroy(newRoot);
            throw;
        }
    }

    private static TextMeshProUGUI CreateLabel(GameObject parent, string name, out RectTransform rect)
    {
        var obj = new GameObject(name, new Il2CppSystem.Type[] {
            Il2CppType.Of<RectTransform>(), Il2CppType.Of<CanvasRenderer>(),
            Il2CppType.Of<TextMeshProUGUI>()
        });
        try
        {
            rect = obj.GetComponent<RectTransform>();
            rect.SetParent(parent.transform, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            var text = obj.GetComponent<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;
            text.richText = false;
            text.enableWordWrapping = false;
            text.enableAutoSizing = false;
            return text;
        }
        catch
        {
            Object.Destroy(obj);
            throw;
        }
    }

    public void Set(bool visible, string text, string header, TextMeshProUGUI source)
    {
        if (!visible)
        {
            if (root != null && root.activeSelf) root.SetActive(false);
            return;
        }
        if (root == null || canvas == null || label == null || headerLabel == null)
        {
            if (root != null) Object.Destroy(root);
            Create();
        }

        // Positions are in canvas units, so the header spacing follows the timer's scale.
        float fontSize = source != null && source.fontSize > 0 ? source.fontSize : 36f;
        ApplyStyle(label, source, fontSize);
        bool showHeader = !string.IsNullOrEmpty(header);
        if (headerLabel.gameObject.activeSelf != showHeader) headerLabel.gameObject.SetActive(showHeader);
        if (showHeader)
        {
            float headerSize = fontSize * CounterText.HeaderScale;
            ApplyStyle(headerLabel, source, headerSize);
            if (headerLabel.text != header) headerLabel.text = header;
            float headerHeight = headerSize * 1.3f;
            Position(headerRect, 12f, headerHeight);
            Position(labelRect, 12f + headerHeight + 4f, fontSize * 1.3f);
        }
        else Position(labelRect, 12f, 120f);

        if (source != null && source.canvas != null && source.canvas.scaleFactor > 0)
            canvas.scaleFactor = source.canvas.scaleFactor;
        if (label.text != text) label.text = text;
        if (!root.activeSelf) root.SetActive(true);
    }

    private static void ApplyStyle(TextMeshProUGUI label, TextMeshProUGUI source, float fontSize)
    {
        // Reuse the timer's font and material for both lines.
        if (source != null)
        {
            if (source.font != null && label.font != source.font) label.font = source.font;
            if (source.fontSharedMaterial != null && label.fontSharedMaterial != source.fontSharedMaterial)
                label.fontSharedMaterial = source.fontSharedMaterial;
            if (label.fontStyle != source.fontStyle) label.fontStyle = source.fontStyle;
            if (label.characterSpacing != source.characterSpacing) label.characterSpacing = source.characterSpacing;
        }
        if (label.font == null) label.font = TMP_Settings.defaultFontAsset;
        if (label.fontSize != fontSize) label.fontSize = fontSize;
    }

    private static void Position(RectTransform rect, float top, float height)
    {
        rect.sizeDelta = new Vector2(0f, height);
        rect.anchoredPosition = new Vector2(0f, -top);
    }

    public void Dispose()
    {
        if (root != null)
        {
            root.SetActive(false);
            Object.Destroy(root);
        }
        root = null;
        canvas = null;
        label = null;
        headerLabel = null;
        labelRect = null;
        headerRect = null;
    }
}
