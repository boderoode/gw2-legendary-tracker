"use strict";
const { downloads } = require("../website/releases.js");
const name = "Gw2LegendaryTracker-Setup-1.2.0.exe";
const url = "https://github.com/boderoode/gw2-legendary-tracker/releases/download/v1.2.0/" + name;
const asset = { name, browser_download_url: url, size: 100, state: "uploaded" };
const release = { tag_name: "v1.2.0", draft: false, prerelease: false, assets: [asset] };
const files = downloads(release);
if (files.length !== 1 || !files[0].installer || files[0].url !== url) throw Error("Missing installer");
for (const change of [
  { draft: true }, { prerelease: true }, { tag_name: "v1.3.0" },
  { assets: null }, { assets: [{ ...asset, state: "starter" }] },
  { assets: [{ ...asset, size: 0 }] },
  { assets: [{ ...asset, browser_download_url: url.replace("github.com", "example.org") }] }
]) {
  if (downloads({ ...release, ...change }).length) throw Error(JSON.stringify(change));
}
