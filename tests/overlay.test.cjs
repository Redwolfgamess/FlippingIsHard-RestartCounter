const test = require("node:test");
const assert = require("node:assert/strict");
const { layoutGlyphs } = require("../assets/overlay.js");
const { refreshUrl } = require("../assets/overlay-refresh.js");

test("glyph layout respects bearings, advances, and scale", () => {
  const glyphs = {
    A: { bearingX: -1, bearingY: 8, width: 6, height: 10, advance: 7 },
    " ": { bearingX: 0, bearingY: 0, width: 0, height: 0, advance: 3 },
    B: { bearingX: 1, bearingY: 7, width: 5, height: 8, advance: 6, scale: 2 }
  };
  const layout = layoutGlyphs("A B", glyphs, 2);
  assert.equal(layout.left, -2);
  assert.equal(layout.above, 28);
  assert.equal(layout.below, 4);
  assert.equal(layout.placements[2].x, 24);
  assert.equal(layout.right, 44);
});

test("missing glyphs fall back to browser text", () => {
  assert.equal(layoutGlyphs("A?", { A: { advance: 1 } }, 1), null);
});

test("supplementary Unicode characters are laid out as single glyphs", () => {
  const glyph = { bearingX: 0, bearingY: 8, width: 6, height: 8, advance: 7 };
  assert.equal(layoutGlyphs("🚀🚀", { "🚀": glyph }, 1).placements.length, 2);
});

test("refresh URLs preserve existing parameters and avoid reload loops", () => {
  const url = refreshUrl("http://127.0.0.1:17864/?theme=dark#preview", "abc123");
  assert.equal(url, "http://127.0.0.1:17864/?theme=dark&_overlay=abc123#preview");
  assert.equal(refreshUrl(url, "abc123"), null);
  assert.match(refreshUrl(url, "def456"), /_overlay=def456/);
});
