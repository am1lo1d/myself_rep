#pragma once

// Built-in 5x7 bitmap font for the UI overlay (M9).
//
// A tiny embedded font keeps the engine free of asset dependencies: text draws
// on any machine without loading a file. Covers ASCII 32..126.

namespace se3d_gl {

// Returns the 5 column bytes for a character, or nullptr when unsupported.
// Each byte holds 7 rows in its low bits, bit 0 = top row.
const unsigned char* glyphColumns(char c);

// Width of one glyph in pixels and the gap between glyphs.
constexpr int kGlyphWidth = 5;
constexpr int kGlyphHeight = 7;
constexpr int kGlyphSpacing = 1;

}  // namespace se3d_gl
