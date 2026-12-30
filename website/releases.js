"use strict";

const repo = "boderoode/gw2-legendary-tracker";
const home = "https://github.com/" + repo + "/releases";
const api = "https://api.github.com/repos/" + repo + "/releases";
const descriptions = {
  "v1.5.0": "Routes voor Return to en 3D-paden",
  "v1.4.0": "Combat Helper en encountergidsen",
  "v1.3.0": "Collecties en routekompas",
  "v1.2.0": "Masteries in de overlay",
  "v1.1.0": "Masteryplan en Fashion Studio",
  "v1.0.0": "Legendarische uitrusting en compacte overlay"
};

function stable(release) {
  return release?.draft === false && release.prerelease === false &&
    /^v\d+\.\d+\.\d+$/.test(release.tag_name);
}

function downloads(release) {
  if (!stable(release) || !Array.isArray(release.assets)) return [];
  const version = release.tag_name.slice(1);
  const names = [
    ["Gw2LegendaryTracker-Setup-" + version + ".exe", "Download v" + version + " (.exe) ↓"],
    ["SHA256SUMS.txt", "SHA-256"]
  ];
  return names.flatMap(([name, label]) => {
    const url = home + "/download/" + release.tag_name + "/" + name;
    const asset = release.assets.find(a => a.name === name && a.browser_download_url === url &&
      a.state === "uploaded" && a.size > 0);
    return asset ? [{ label, url, size: asset.size, installer: name.endsWith(".exe") }] : [];
  });
}

function link(url, label) {
  const a = document.createElement("a");
  a.href = url;
  a.download = "";
  a.textContent = label;
  return a;
}

async function read(endpoint) {
  const response = await fetch(api + endpoint, { credentials: "omit", referrerPolicy: "no-referrer" });
  if (!response.ok) throw new Error("GitHub " + response.status);
  return response.json();
}

async function showLatest() {
  const release = await read("/latest");
  const files = downloads(release);
  const installer = files.find(item => item.installer);
  if (!installer) return;
  const links = files.map(file => {
    const a = link(file.url, file.label);
    if (file.installer) a.className = "button";
    return a;
  });
  const note = document.createElement("small");
  note.textContent = "Installatiebestand · " + (installer.size / 1000000).toFixed(1).replace(".", ",") + " MB · Windows x64";
  document.getElementById("download").replaceChildren(...links, note);
  document.getElementById("preview").hidden = !/^v1\.[0-3]\./.test(release.tag_name);
}

async function showHistory() {
  const releases = await read("?per_page=100");
  const rows = [];
  for (const release of releases) {
    const installer = downloads(release).find(file => file.installer);
    if (!installer) continue;
    const row = document.createElement("li");
    const version = document.createElement("b");
    version.textContent = release.tag_name;
    const text = document.createElement("span");
    const date = document.createElement("time");
    date.dateTime = release.published_at;
    date.textContent = new Date(release.published_at).toLocaleDateString("nl-NL", {dateStyle:"medium"});
    text.textContent = descriptions[release.tag_name] ?? release.name ?? "Windows x64";
    const button = link(installer.url, "Download .exe ↓");
    button.setAttribute("aria-label", installer.label);
    row.append(version, text, date, button);
    rows.push(row);
  }
  if (rows.length) document.getElementById("history").replaceChildren(...rows);
}

// The HTML links remain usable if GitHub is unavailable or rate-limited.
if (typeof document !== "undefined") Promise.allSettled([showLatest(), showHistory()]);
if (typeof module !== "undefined") module.exports = { stable, downloads };
