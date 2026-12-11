// Renders app-icon.jpg (the "7" mascot) to the PNG icons in public/ with the Chromium that the E2E tests install.
// From the repo root, after `dotnet build tests/Frontend.E2E` and its `playwright.ps1 install chromium`:
//   P=tests/Frontend.E2E/bin/Debug/net10.0/.playwright
//   $P/node/win32_x64/node.exe src/Frontend/icons/render-icons.js "$PWD/$P/package" src/Frontend/icons/app-icon.jpg src/Frontend/public
// The picture is centred on a square of its own corner colour, its edges faded into it. `scale` is the
// picture's height as a share of the icon: the maskable icon keeps it inside the central circle that
// every launcher's crop leaves visible.
const path = require('path');
const fs = require('fs');
const { chromium } = require(process.argv[2]);
const [imageFile, outDir] = process.argv.slice(3);
const image = `data:image/jpeg;base64,${fs.readFileSync(imageFile).toString('base64')}`;
const icons = [
  { name: 'icon-192.png', size: 192, scale: 0.98 },
  { name: 'icon-512.png', size: 512, scale: 0.98 },
  { name: 'icon-maskable-512.png', size: 512, scale: 0.74 },
  { name: 'apple-touch-icon.png', size: 180, scale: 0.98 },
];
(async () => {
  const browser = await chromium.launch();
  const page = await browser.newPage();
  await page.setContent(`<img src="${image}">`);
  const background = await page.evaluate(async () => {
    const img = document.querySelector('img');
    await img.decode();
    const canvas = document.createElement('canvas');
    [canvas.width, canvas.height] = [img.naturalWidth, img.naturalHeight];
    const context = canvas.getContext('2d');
    context.drawImage(img, 0, 0);
    const [r, g, b] = context.getImageData(2, 2, 1, 1).data;
    return `rgb(${r}, ${g}, ${b})`;
  });
  for (const { name, size, scale } of icons) {
    await page.setViewportSize({ width: size, height: size });
    await page.setContent(`<html><body style="margin:0;width:${size}px;height:${size}px;background:${background};
      display:flex;align-items:center;justify-content:center;overflow:hidden">
      <img src="${image}" style="height:${Math.round(size * scale)}px;
        -webkit-mask-image:radial-gradient(closest-side, #000 82%, transparent 100%);
        mask-image:radial-gradient(closest-side, #000 82%, transparent 100%)"></body></html>`);
    await page.evaluate(() => document.querySelector('img').decode());
    await page.screenshot({ path: path.join(outDir, name) });
  }
  await browser.close();
})();
