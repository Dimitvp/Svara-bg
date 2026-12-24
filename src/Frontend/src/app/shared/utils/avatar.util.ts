/**
 * Computes the CSS [ngStyle] for an absolutely-positioned avatar img inside
 * a circle container of `size` × `size` pixels.
 * The coordinate space mirrors the 220px editor: offsetX/Y are pixels from the
 * circle's top-left, zoom is a percentage (100–250) of the 400px base width.
 */
export function avatarPositionStyle(
  size:    number,
  offsetX: number | null | undefined,
  offsetY: number | null | undefined,
  zoom:    number | null | undefined,
): Record<string, string> {
  // No crop data (default avatar or unedited upload) — fill and centre the circle.
  if (zoom == null && offsetX == null && offsetY == null) {
    return {
      position:          'absolute',
      width:             '100%',
      height:            '100%',
      left:              '0',
      top:               '0',
      'object-fit':      'cover',
      'object-position': 'center',
      'border-radius':   '0',
      'user-select':     'none',
    };
  }
  const z     = zoom    ?? 140;
  const ox    = offsetX ?? 0;
  const oy    = offsetY ?? 0;
  const scale = size / 220;
  const w     = (z / 100) * 400 * scale;
  return {
    position:        'absolute',
    width:           `${w}px`,
    height:          'auto',
    left:            `${ox * scale}px`,
    top:             `${oy * scale}px`,
    'border-radius': '0',
    'user-select':   'none',
  };
}
