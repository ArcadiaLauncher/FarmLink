const page = document.documentElement;
page.classList.add("js");

// The instructions: one tab at a time. The address decides which one, so a link can point to it.
const tabs = [...document.querySelectorAll("[role=tab]")];
function show() {
  const wanted = tabs.find(tab => tab.hash === location.hash);
  if (!wanted && tabs.some(tab => tab.getAttribute("aria-selected") === "true")) return;
  for (const tab of tabs) {
    const isOpen = tab === (wanted ?? tabs[0]);
    tab.setAttribute("aria-selected", isOpen);
    tab.tabIndex = isOpen ? 0 : -1;
    document.querySelector(tab.hash).classList.toggle("open", isOpen);
  }
  if (wanted) document.getElementById("guide").scrollIntoView();
}
addEventListener("hashchange", show);

// A link to one of the answers opens it.
function unfold() {
  const answer = [...document.querySelectorAll("details[id]")].find(one => "#" + one.id === location.hash);
  if (!answer) return;
  answer.open = true;
  answer.scrollIntoView({ behavior: "instant" }); // a smooth way there stops when the page changes
}
addEventListener("hashchange", unfold);
addEventListener("load", unfold);

document.querySelector("[role=tablist]").addEventListener("keydown", event => {
  const step = { ArrowRight: 1, ArrowLeft: -1 }[event.key];
  const at = tabs.indexOf(document.activeElement);
  if (!step || at < 0) return;
  const next = tabs[(at + step + tabs.length) % tabs.length];
  location.hash = next.hash;
  next.focus({ preventScroll: true });
});
show();

// Every step can be ticked off. The browser remembers the ticks, and they fill the energy bar.
let done = {};
try { done = JSON.parse(localStorage.getItem("farmlink-steps")) ?? {}; } catch { } // a private window may forbid it
const guides = tabs.map(tab => document.querySelector(tab.hash));
function count() {
  for (const guide of guides) {
    const steps = guide.querySelectorAll(".tick"), ready = guide.querySelectorAll('.tick[aria-pressed="true"]').length;
    guide.querySelector(".count").textContent = ready === steps.length ? "All done!" : `${ready} of ${steps.length} done`;
    if (guide.classList.contains("open")) document.querySelector(".energy i").style.height = `${Math.max(8, 100 * ready / steps.length)}%`;
  }
}
for (const guide of guides) {
  guide.querySelectorAll(".steps > li").forEach((step, i) => {
    const tick = document.createElement("button"), name = `${guide.id}-${i + 1}`;
    tick.type = "button";
    tick.className = "tick";
    tick.textContent = i + 1;
    tick.title = "Tick this step off";
    tick.setAttribute("aria-label", `Step ${i + 1} done`);
    tick.setAttribute("aria-pressed", Boolean(done[name]));
    tick.addEventListener("click", () => {
      done[name] = !done[name];
      tick.setAttribute("aria-pressed", done[name]);
      try { localStorage.setItem("farmlink-steps", JSON.stringify(done)); } catch { }
      count();
    });
    step.prepend(tick);
  });
}
addEventListener("hashchange", count);
count();

// The clock shows the visitor's own time and season. Its two small pictures change them.
const night = document.getElementById("night"), season = document.getElementById("season"), hand = document.getElementById("hand");
const seasons = ["spring", "summer", "fall", "winter"];
let today = Math.floor(((new Date().getMonth() + 10) % 12) / 3); // March, April and May are spring
function setSeason(number) {
  today = number % 4;
  page.classList.remove(...seasons);
  page.classList.add(seasons[today]);
  season.setAttribute("aria-label", `Season: ${seasons[today]}. Show the next one`);
}
function setNight(isNight) {
  page.classList.toggle("night", isNight);
  night.setAttribute("aria-pressed", isNight);
  hand.src = isNight ? "/img/moon.png" : "/img/sun.png";
}
function tick() {
  const now = new Date(), hour = now.getHours();
  document.querySelector(".day").textContent = now.toLocaleDateString("en", { weekday: "short" }) + ". " + now.getDate();
  const minutes = String(Math.floor(now.getMinutes() / 10) * 10).padStart(2, "0"); // in steps of ten minutes, like on the farm
  document.querySelector(".hour").textContent = `${hour % 12 || 12}:${minutes} ${hour < 12 ? "am" : "pm"}`;
  const angle = Math.PI * Math.min(1, ((hour + 18) % 24 + now.getMinutes() / 60) / 20); // from 6 am at the top to 2 am at the bottom
  hand.style.left = `calc(${Math.round(24.5 - 17 * Math.sin(angle))} * var(--p))`;
  hand.style.top = `calc(${Math.round(26.5 - 17 * Math.cos(angle))} * var(--p))`;
}
setSeason(today);
setNight(new Date().getHours() >= 19 || new Date().getHours() < 6);
night.addEventListener("click", () => setNight(!page.classList.contains("night")));
season.addEventListener("click", () => setSeason(today + 1));
tick();
setInterval(tick, 30000);

// Clover speaks letter by letter. The rest of the text is already there, only invisible, so nothing jumps and screen readers get all of it.
const speech = document.getElementById("speech"), words = speech.textContent;
if (!matchMedia("(prefers-reduced-motion: reduce)").matches) {
  const rest = document.createElement("i");
  let at = 0;
  const say = () => {
    at = Math.min(words.length, at + 2);
    rest.textContent = words.slice(at);
    speech.replaceChildren(words.slice(0, at), rest);
    if (at === words.length) clearInterval(talking);
  };
  const talking = setInterval(say, 30);
  speech.closest(".talk").addEventListener("click", () => { at = words.length; say(); }, { once: true });
  say();
}

// The toolbar marks the part of the page that is on the screen.
const tools = [...document.querySelectorAll(".toolbar a")];
let isWaiting = false, last = scrollY;
function mark() {
  isWaiting = false;
  if (Math.abs(scrollY - last) > 8) {
    page.classList.toggle("reading", scrollY > last); // on the way down, the toolbar would cover the text
    last = scrollY;
  }
  const middle = innerHeight * 0.45, over = id => document.getElementById(id).getBoundingClientRect().top < middle;
  const here = over("help") ? "#help" : over("guide") ? "#" + document.querySelector(".book .open").id : over("how") ? "#how" : "#top";
  for (const tool of tools) tool.classList.toggle("here", tool.hash === here);
  page.classList.toggle("scrolled", scrollY > 320); // before that, the toolbar would cover what Clover says
}
for (const event of ["scroll", "resize", "hashchange"]) addEventListener(event, () => { if (!isWaiting) { isWaiting = true; requestAnimationFrame(mark); } }, { passive: true });
mark();

document.getElementById("plain").addEventListener("click", event => {
  event.currentTarget.setAttribute("aria-pressed", page.classList.toggle("plain"));
});
