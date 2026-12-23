"use strict";

// Use glyph bearings and advances to place each character on a shared baseline.
// Positions are in atlas pixels. The caller scales them to the timer's screen size.
function layoutGlyphs(text, glyphs, scale) {
  let cursor = 0;
  let left = 0;
  let right = 0;
  let above = 0;
  let below = 0;
  const placements = [];
  for (const character of text) {
    const glyph = glyphs[character];
    if (!glyph) return null;
    const glyphScale = scale * (glyph.scale || 1);
    const x = cursor + glyph.bearingX * glyphScale;
    const top = -glyph.bearingY * glyphScale;
    const width = glyph.width * glyphScale;
    const height = glyph.height * glyphScale;
    placements.push({ character, x, top, width, height });
    left = Math.min(left, x);
    right = Math.max(right, x + width);
    above = Math.max(above, -top);
    below = Math.max(below, top + height);
    cursor += glyph.advance * glyphScale;
  }
  return { placements, left, right: Math.max(right, cursor), above, below };
}

async function loadAtlas(endpoint, version) {
  const base = `${endpoint}/font-atlas/${version}`;
  const [metadataResponse, imageResponse] = await Promise.all([
    fetch(base + ".json", { cache: "no-store" }),
    fetch(base + ".png", { cache: "no-store" })
  ]);
  if (!metadataResponse.ok || !imageResponse.ok) throw new Error("Atlas unavailable");
  const metadata = await metadataResponse.json();
  const image = await createImageBitmap(await imageResponse.blob());
  try {
    if (image.width !== metadata.width || image.height !== metadata.height || metadata.pointSize <= 0)
      throw new Error("Invalid atlas dimensions");
    const source = document.createElement("canvas");
    source.width = image.width;
    source.height = image.height;
    const context = source.getContext("2d", { willReadFrequently: true });
    context.drawImage(image, 0, 0);

    // Unity atlases may store the distance field in alpha or in a color channel.
    const pixels = context.getImageData(0, 0, source.width, source.height).data;
    let hasAlpha = false;
    for (let i = 3; i < pixels.length; i += 4) {
      if (pixels[i] !== 255) { hasAlpha = true; break; }
    }
    // Convert the SDF to alpha masks once per atlas; subsequent draws reuse the sprites.
    const sprites = {};
    for (const [character, glyph] of Object.entries(metadata.glyphs)) {
      if (!glyph.width || !glyph.height) continue;
      const sprite = document.createElement("canvas");
      sprite.width = glyph.width;
      sprite.height = glyph.height;
      const spriteContext = sprite.getContext("2d");
      const data = context.getImageData(glyph.x, glyph.y, glyph.width, glyph.height);
      for (let i = 0; i < data.data.length; i += 4) {
        const value = data.data[i + (hasAlpha ? 3 : 0)] / 255;
        // Smooth the SDF edge and approximate TextMeshPro's bold weight.
        const edge = metadata.bold ? 0.45 : 0.5;
        const t = Math.max(0, Math.min(1, (value - edge + 0.06) / 0.12));
        const alpha = metadata.sdf ? t * t * (3 - 2 * t) : value;
        data.data[i] = data.data[i + 1] = data.data[i + 2] = 255;
        data.data[i + 3] = Math.round(alpha * 255);
      }
      spriteContext.putImageData(data, 0, 0);
      sprites[character] = sprite;
    }
    return { ...metadata, sprites };
  } finally {
    image.close();
  }
}

function drawAtlas(canvas, atlas, text, fontPixels) {
  const scale = fontPixels / atlas.pointSize * (atlas.faceScale || 1);
  const layout = layoutGlyphs(text, atlas.glyphs, scale);
  if (!layout) return false;
  const padding = 5;
  const width = Math.ceil(layout.right - layout.left + padding * 2);
  const height = Math.ceil(layout.above + layout.below + padding * 2);
  const ratio = Math.min(window.devicePixelRatio || 1, 2);
  canvas.width = Math.ceil(width * ratio);
  canvas.height = Math.ceil(height * ratio);
  canvas.style.width = width + "px";
  canvas.style.height = height + "px";

  // Apply the shadow once to the composed text so adjacent glyphs do not overlap it.
  const textLayer = document.createElement("canvas");
  textLayer.width = canvas.width;
  textLayer.height = canvas.height;
  const layer = textLayer.getContext("2d");
  layer.scale(ratio, ratio);
  for (const glyph of layout.placements) {
    const sprite = atlas.sprites[glyph.character];
    if (sprite) layer.drawImage(sprite, glyph.x - layout.left + padding,
      glyph.top + layout.above + padding, glyph.width, glyph.height);
  }
  const context = canvas.getContext("2d");
  context.shadowColor = "black";
  context.shadowBlur = 2 * ratio;
  context.shadowOffsetX = ratio;
  context.shadowOffsetY = 2 * ratio;
  context.drawImage(textLayer, 0, 0);
  return true;
}

function startOverlay() {
  const endpoint = "http://127.0.0.1:17864";
  const counter = document.getElementById("counter");
  const header = document.getElementById("header");
  const textOverlay = document.getElementById("text-overlay");
  const atlasOverlay = document.getElementById("atlas-overlay");
  const headerCanvas = document.getElementById("game-header");
  const canvas = document.getElementById("game-counter");
  let customFont;
  let atlas;
  let atlasVersion;
  let loadingVersion;
  let retryAfter = 0;
  let lastDraw = "";

  async function requestAtlas(version) {
    loadingVersion = version;
    try {
      const loaded = await loadAtlas(endpoint, version);
      if (atlasVersion === version) { atlas = loaded; lastDraw = ""; }
    } catch (_) {
      if (atlasVersion === version) retryAfter = Date.now() + 10000;
    } finally {
      if (loadingVersion === version) loadingVersion = undefined;
    }
  }

  async function poll() {
    try {
      const response = await fetch(endpoint + "/state", { cache: "no-store" });
      if (!response.ok) throw new Error("Counter unavailable");
      const state = await response.json();
      if (state.customFont && !customFont) {
        customFont = new FontFace("RestartOverlayCustom", `url("${endpoint}/font")`);
        customFont.load().then(font => document.fonts.add(font)).catch(() => {});
      }
      const version = state.customFont ? null : state.fontAtlasVersion;
      if (version !== atlasVersion) {
        atlasVersion = version;
        atlas = undefined;
        retryAfter = 0;
        lastDraw = "";
      }
      if (version && !atlas && loadingVersion !== version && Date.now() >= retryAfter)
        requestAtlas(version);

      const today = Number.isInteger(state.todayCount) ? state.todayCount : 0;
      const total = Number.isInteger(state.totalCount) ? state.totalCount : "—";
      const text = typeof state.displayText === "string" ? state.displayText : `Restarts | Today: ${today} | Total: ${total}`;
      const heading = typeof state.displayHeader === "string" ? state.displayHeader : "";
      const headerScale = Number.isFinite(state.headerScale) && state.headerScale > 0 ? state.headerScale : 1.25;
      const fontVh = Number.isFinite(state.fontVh) ? state.fontVh : 3.7;
      const fontPixels = fontVh * window.innerHeight / 100;
      // Repaint only when the displayed content, scale, or atlas changes.
      const drawKey = JSON.stringify([version, text, heading, fontPixels, headerScale, window.devicePixelRatio]);
      let useAtlas = false;
      if (state.visible && atlas) {
        try {
          if (lastDraw === drawKey) useAtlas = true;
          else if (drawAtlas(canvas, atlas, text, fontPixels) &&
                   (!heading || drawAtlas(headerCanvas, atlas, heading, fontPixels * headerScale))) {
            lastDraw = drawKey;
            useAtlas = true;
          }
        } catch (_) {
          atlas = undefined;
          retryAfter = Date.now() + 10000;
        }
      }
      atlasOverlay.style.display = state.visible && useAtlas ? "flex" : "none";
      headerCanvas.style.display = heading ? "block" : "none";
      textOverlay.style.display = state.visible && !useAtlas ? "flex" : "none";
      textOverlay.style.fontSize = fontVh + "vh";
      header.style.fontSize = headerScale + "em";
      header.style.display = heading ? "block" : "none";
      const gameFont = state.fontName ? JSON.stringify(state.fontName) + "," : "";
      textOverlay.style.fontFamily = (state.customFont ? '"RestartOverlayCustom",' : "") +
        gameFont + '"Arial Black", Impact, sans-serif';
      counter.textContent = text;
      header.textContent = heading;
    } catch (_) {
      textOverlay.style.display = "none";
      atlasOverlay.style.display = "none";
    }
    // Schedule after completion so slow requests never overlap.
    setTimeout(poll, 500);
  }
  poll();
}

if (typeof document !== "undefined") startOverlay();
if (typeof module !== "undefined") module.exports = { layoutGlyphs };
