// Packs website/ into site/, which is what Vercel publishes. A visit then takes a handful of requests instead of about fifty.
// Small pictures and the fonts go into the files that use them. Everything else gets a name with its fingerprint, so browsers keep it for a year.
// Needs nothing but Node: node tools/site.mjs
import { createHash } from "node:crypto";
import { cpSync, mkdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { basename, extname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { brotliCompressSync } from "node:zlib";

const root = fileURLToPath(new URL("..", import.meta.url)), from = join(root, "website"), to = join(root, "site");
const SMALL = 2000; // bytes
const KEPT = ["/img/icon.png", "/img/share.png"]; // search engines and link previews know these by name
const kinds = { ".png": "image/png", ".webp": "image/webp", ".ttf": "font/ttf" };

rmSync(to, { recursive: true, force: true });
mkdirSync(join(to, "a"), { recursive: true });

/** Publish a file under a name that changes with its content. */
function publish(name, content) {
  const end = extname(name), print = createHash("sha256").update(content).digest("hex").slice(0, 10);
  const place = `/a/${basename(name, end)}.${print}${end}`;
  writeFileSync(join(to, place), content);
  return place;
}

function place(path) {
  const content = readFileSync(join(from, path)), kind = kinds[extname(path)];
  return content.length <= SMALL || path.startsWith("/fonts/") ? `data:${kind};base64,${content.toString("base64")}` : publish(path, content);
}

const read = (name) => readFileSync(join(from, name), "utf8").replaceAll("\r\n", "\n");
const pack = (text) => text.replace(/(?<=["(])\/(?:img|fonts)\/[\w.-]+(?=[")])/g, (path) => KEPT.includes(path) ? path : place(path));

const css = publish("site.css", pack(read("site.css"))), scripts = [];
for (const [name, script] of [["index.html", "site.js"], ["play.html", "play.js"]]) { // play.html is the friend's page
  const js = publish(script, pack(read(script)));
  const page = pack(read(name).replace(/<link rel="preload"[^>]*>\n/, "")).replace('"/site.css"', `"${css}"`).replace(`"/${script}"`, `"${js}"`);
  if (!page.includes(css) || !page.includes(js)) throw new Error(`${name} doesn't use its stylesheet or script any more.`);
  writeFileSync(join(to, name), page);
  scripts.push(js);
}
for (const path of [...KEPT, "/robots.txt"]) cpSync(join(from, path), join(to, path));

for (const name of ["/index.html", "/play.html", css, ...scripts]) {
  const content = readFileSync(join(to, name));
  console.log(`${name}: ${content.length} bytes, ${brotliCompressSync(content).length} compressed`);
}
