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
document.querySelector("[role=tablist]").addEventListener("keydown", event => {
  const step = { ArrowRight: 1, ArrowLeft: -1 }[event.key];
  const at = tabs.indexOf(document.activeElement);
  if (!step || at < 0) return;
  const next = tabs[(at + step + tabs.length) % tabs.length];
  location.hash = next.hash;
  next.focus({ preventScroll: true });
});
show();

// The clock shows the visitor's own time. A click changes between day and night.
const clock = document.getElementById("clock");
function setNight(isNight) {
  page.classList.toggle("night", isNight);
  clock.setAttribute("aria-pressed", isNight);
}
function tick() {
  const now = new Date();
  clock.querySelector(".day").textContent = now.toLocaleDateString("en", { weekday: "short" }) + ". " + now.getDate();
  const minutes = String(Math.floor(now.getMinutes() / 10) * 10).padStart(2, "0"); // in steps of ten minutes, like on the farm
  clock.querySelector(".hour").textContent = `${now.getHours() % 12 || 12}:${minutes} ${now.getHours() < 12 ? "am" : "pm"}`;
}
setNight(new Date().getHours() >= 19 || new Date().getHours() < 6);
clock.addEventListener("click", () => setNight(!page.classList.contains("night")));
tick();
setInterval(tick, 30000);

document.getElementById("plain").addEventListener("click", event => {
  event.currentTarget.setAttribute("aria-pressed", page.classList.toggle("plain"));
});
