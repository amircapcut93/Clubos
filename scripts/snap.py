#!/usr/bin/env python3
"""Build React+Tailwind (dist/) and capture crisp 1440x920@1.5x live previews."""
import os, re, sys, time, json, subprocess, urllib.request
from selenium import webdriver
from selenium.webdriver.chrome.options import Options

APP_DIR = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
DIST = os.path.join(APP_DIR, "dist")
OUT = "/working_dir/c_acc8a7b1742e8bf8/artifacts/file_generation/ttl=63d/output/tauri_v30_screenshots"
os.makedirs(OUT, exist_ok=True)

if "--no-build" not in sys.argv:
    res = subprocess.run(["npm", "run", "build"], cwd=APP_DIR, capture_output=True, text=True)
    if res.returncode != 0:
        print(res.stdout)
        print(res.stderr)
        sys.exit(res.returncode)
    print("Vite build OK")

def api(method, path, body=None):
    data = json.dumps(body).encode("utf-8") if body is not None else None
    headers = {"Content-Type": "application/json"} if data else {}
    req = urllib.request.Request(f"http://127.0.0.1:43880{path}", data=data, headers=headers, method=method)
    with urllib.request.urlopen(req, timeout=5) as resp:
        return json.loads(resp.read().decode("utf-8"))

boot = api("GET", "/api/bootstrap")
mcp = api("POST", "/mcp", {"jsonrpc": "2.0", "id": 1, "method": "tools/list"})

with open(os.path.join(DIST, "index.html"), "r", encoding="utf-8") as f:
    html = f.read()

def inline_css(m):
    href = m.group(1).lstrip("./")
    with open(os.path.join(DIST, href), "r", encoding="utf-8") as cf:
        return f"<style>{cf.read()}</style>"

def inline_js(m):
    src = m.group(1).lstrip("./")
    with open(os.path.join(DIST, src), "r", encoding="utf-8") as jf:
        return f'<script type="module">{jf.read()}</script>'

html = re.sub(r'<link[^>]+rel="stylesheet"[^>]+href="([^"]+)"[^>]*>', inline_css, html)
html = re.sub(r'<script[^>]+src="([^"]+)"[^>]*></script>', inline_js, html)

inject = f"""<script>
window.__CLUBOS_BOOT__ = {json.dumps(boot, ensure_ascii=False)};
window.__CLUBOS_MCP__ = {json.dumps(mcp, ensure_ascii=False)};
(function() {{
  const origFetch = window.fetch;
  window.fetch = async function(url, opts) {{
    if (typeof url === 'string' && url.includes('/api/bootstrap'))
      return new Response(JSON.stringify(window.__CLUBOS_BOOT__), {{ status: 200, headers: {{ 'Content-Type': 'application/json' }} }});
    if (typeof url === 'string' && url.includes('/mcp'))
      return new Response(JSON.stringify(window.__CLUBOS_MCP__), {{ status: 200, headers: {{ 'Content-Type': 'application/json' }} }});
    return origFetch.apply(this, arguments);
  }};
}})();
</script>
"""
snap_html = os.path.join(DIST, "_snap_tmp.html")
with open(snap_html, "w", encoding="utf-8") as f:
    f.write(html.replace("</head>", inject + "</head>", 1))

SHOTS = [
    ("dashboard", "alabaster-studio", False, "ClubOS_v30_01_Dashboard_Light.png"),
    ("reports",   "alabaster-studio", False, "ClubOS_v30_02_Reports_Light.png"),
    ("members",   "alabaster-studio", False, "ClubOS_v30_03_Members_Light.png"),
    ("dashboard", "alabaster-studio", True,  "ClubOS_v30_04_Hamburger_Light.png"),
    ("reports",   "obsidian-coral",   False, "ClubOS_v30_05_Reports_ObsidianDark.png"),
]

opts = Options()
opts.binary_location = "/usr/bin/chromium" if os.path.exists("/usr/bin/chromium") else "/usr/bin/google-chrome"
opts.add_argument("--headless=new")
opts.add_argument("--no-sandbox")
opts.add_argument("--disable-dev-shm-usage")
opts.add_argument("--disable-gpu")
opts.add_argument("--window-size=1440,920")
opts.add_argument("--force-device-scale-factor=1.5")
opts.set_capability("goog:loggingPrefs", {"browser": "ALL"})

driver = webdriver.Chrome(options=opts)
try:
    driver.get(f"file://{snap_html}")
    time.sleep(1.0)
    for route, skin, open_menu, fname in SHOTS:
        driver.execute_script(f"document.documentElement.setAttribute('data-skin', '{skin}');")
        driver.execute_script(f"window.__CLUBOS_NAV__ && window.__CLUBOS_NAV__('{route}'); window.scrollTo(0,0);")
        time.sleep(0.35)
        driver.execute_script(f"window.__CLUBOS_SET_MENU__ && window.__CLUBOS_SET_MENU__({'true' if open_menu else 'false'});")
        time.sleep(0.35)
        out_p = os.path.join(OUT, fname)
        driver.save_screenshot(out_p)
        overflow = driver.execute_script("return document.documentElement.scrollWidth > window.innerWidth;")
        print(f"OK {fname} | overflow={overflow}")
    severe = [l for l in driver.get_log("browser") if l.get("level") == "SEVERE"]
    print(f"SEVERE console errors: {len(severe)}")
finally:
    driver.quit()
    if os.path.exists(snap_html):
        os.remove(snap_html)
