import { svgElement } from './svg-element';

const RED = '#c62828';
const FUR = '#f4f6fb';
const OUTLINE = '#05060a';

/**
 * Puts a Christmas hat on Чечак for December and January: a red hat sitting on top of the 7, behind
 * his eyes and eyebrows so they still show, its tip flopping forward with a pompom. It goes inside
 * his own drawing, so it hops, turns and looks around with him. Returns a function that takes it off.
 */
export function putOnChristmasHat(svg: SVGSVGElement): () => void {
  // His eyes and eyebrows, in the body's coordinates (the top-left corner of the 7).
  const eyes = svg.querySelector('g[class$="-chk-hop"] g[class$="-chk-blink"]')?.parentElement;
  if (!eyes) return () => {};

  const line = { stroke: OUTLINE, 'stroke-width': 1.1, 'stroke-linejoin': 'round' };
  const hat = svgElement('g', { class: 'scene-christmas-hat', transform: 'translate(0 11) rotate(-8 25 -12)' },
    svgElement('path', { d: 'M15 -12C16 -22 21 -30 28 -32C33 -33 37 -30 38 -25C39 -21 37 -17 36 -12Z', fill: RED, ...line }),
    svgElement('path', { d: 'M28 -32C34 -35 40 -33 43 -27C44 -24 44 -21 43 -19L40 -20C40 -24 37 -28 33 -29Z', fill: RED, ...line }),
    svgElement('circle', { cx: 42.5, cy: -18, r: 3.4, fill: FUR, stroke: OUTLINE, 'stroke-width': 1 }),
    svgElement('rect', { x: 12.5, y: -14, width: 26, height: 5.5, rx: 2.7, fill: FUR, ...line }),
  );
  eyes.before(hat);
  return () => hat.remove();
}
