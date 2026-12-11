const SVG_NS = 'http://www.w3.org/2000/svg';

/** Creates an SVG element with its attributes and children, for drawing into a scene. */
export function svgElement<K extends keyof SVGElementTagNameMap>(
  tag: K, attributes: Record<string, string | number>, ...children: Element[]
): SVGElementTagNameMap[K] {
  const node = document.createElementNS(SVG_NS, tag);
  for (const [name, value] of Object.entries(attributes)) node.setAttribute(name, String(value));
  node.append(...children);
  return node;
}

/** Puts `node` just before the scene's `<!-- ── NAME … -->` section comment, or at the end. */
export function insertBeforeSection(svg: SVGSVGElement, section: string, node: Element): void {
  const marker = [...svg.childNodes].find(child => child.nodeType === Node.COMMENT_NODE && child.textContent?.includes(section));
  if (marker) svg.insertBefore(node, marker);
  else svg.appendChild(node);
}

/** A small seeded random generator: the same drawing on every visit. */
export function seededRandom(seed: number): () => number {
  let a = seed >>> 0;
  return () => {
    a = (a + 0x6d2b79f5) >>> 0;
    let t = a;
    t = Math.imul(t ^ (t >>> 15), t | 1);
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61);
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
