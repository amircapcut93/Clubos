mod mcp;
mod models;
mod store;

use models::{json_escape, parse_flat_json};
use std::env;
use std::fs;
use std::io::{Read, Write};
use std::net::{TcpListener, TcpStream};
use std::path::{Path, PathBuf};
use std::sync::{Arc, Mutex};
use std::thread;
use store::ClubStore;

fn main() {
    let port = env::var("CLUBOS_PORT").unwrap_or_else(|_| "43880".to_string());
    let addr = format!("127.0.0.1:{}", port);
    let root_dir = env::current_dir().unwrap_or_else(|_| PathBuf::from("."));
    let www_dir = root_dir.join("wwwroot");
    let data_dir = root_dir.clone();

    let state = Arc::new(Mutex::new(ClubStore::seeded()));
    let listener = TcpListener::bind(&addr).expect("Failed to bind ClubOS Rust HTTP/MCP server");

    println!("============================================================");
    println!("  ClubOS — ALPHA FITNESS GYM (Pure-Rust v2.0.0)");
    println!("  Live UI & REST API : http://{}", addr);
    println!("  Local MCP Endpoint : http://{}/mcp", addr);
    println!("  Static Web Root    : {}", www_dir.display());
    println!("============================================================");

    for stream in listener.incoming() {
        if let Ok(stream) = stream {
            let st = Arc::clone(&state);
            let www = www_dir.clone();
            let ddir = data_dir.clone();
            thread::spawn(move || {
                handle_client(stream, st, &www, &ddir);
            });
        }
    }
}

fn read_http_request(stream: &mut TcpStream) -> Option<(String, String, String)> {
    let mut buf = [0u8; 65536];
    let n = stream.read(&mut buf).ok()?;
    if n == 0 {
        return None;
    }
    let raw = String::from_utf8_lossy(&buf[..n]).to_string();
    let mut parts = raw.splitn(2, "\r\n\r\n");
    let head = parts.next()?;
    let mut body = parts.next().unwrap_or("").to_string();

    let mut lines = head.lines();
    let req_line = lines.next()?;
    let mut rl_parts = req_line.split_whitespace();
    let method = rl_parts.next()?.to_string();
    let path = rl_parts.next()?.to_string();

    let mut content_len: usize = 0;
    for line in lines {
        if let Some((k, v)) = line.split_once(':') {
            if k.trim().eq_ignore_ascii_case("content-length") {
                content_len = v.trim().parse().unwrap_or(0);
            }
        }
    }
    while body.as_bytes().len() < content_len {
        let mut more = [0u8; 8192];
        match stream.read(&mut more) {
            Ok(0) | Err(_) => break,
            Ok(m) => body.push_str(&String::from_utf8_lossy(&more[..m])),
        }
    }
    Some((method, path, body))
}

fn send_response(stream: &mut TcpStream, status: &str, content_type: &str, body: &[u8]) {
    let header = format!(
        "HTTP/1.1 {}\r\nContent-Type: {}\r\nContent-Length: {}\r\nAccess-Control-Allow-Origin: *\r\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\r\nAccess-Control-Allow-Headers: Content-Type, Authorization\r\nCache-Control: no-cache\r\nConnection: close\r\n\r\n",
        status,
        content_type,
        body.len()
    );
    let _ = stream.write_all(header.as_bytes());
    let _ = stream.write_all(body);
    let _ = stream.flush();
}

fn send_json(stream: &mut TcpStream, status: &str, json: &str) {
    send_response(stream, status, "application/json; charset=utf-8", json.as_bytes());
}

fn url_decode_simple(s: &str) -> String {
    let mut out = Vec::new();
    let bytes = s.as_bytes();
    let mut i = 0;
    while i < bytes.len() {
        if bytes[i] == b'%' && i + 2 < bytes.len() {
            if let Ok(hex) = std::str::from_utf8(&bytes[i + 1..i + 3]) {
                if let Ok(val) = u8::from_str_radix(hex, 16) {
                    out.push(val);
                    i += 3;
                    continue;
                }
            }
        } else if bytes[i] == b'+' {
            out.push(b' ');
            i += 1;
            continue;
        }
        out.push(bytes[i]);
        i += 1;
    }
    String::from_utf8_lossy(&out).to_string()
}

fn handle_client(
    mut stream: TcpStream,
    state: Arc<Mutex<ClubStore>>,
    www_dir: &Path,
    data_dir: &Path,
) {
    let (method, full_path, body) = match read_http_request(&mut stream) {
        Some(v) => v,
        None => return,
    };

    if method == "OPTIONS" {
        send_response(&mut stream, "204 No Content", "text/plain", b"");
        return;
    }

    let (path, query) = full_path
        .split_once('?')
        .map(|(p, q)| (p, Some(q)))
        .unwrap_or((full_path.as_str(), None));

    // Local JSON-RPC 2.0 MCP Server
    if method == "POST" && path == "/mcp" {
        let mut st = state.lock().unwrap();
        let resp = mcp::handle_mcp_request(&body, &mut st, data_dir);
        send_json(&mut stream, "200 OK", &resp);
        return;
    }

    // REST API Endpoints
    if path.starts_with("/api/") {
        let mut st = state.lock().unwrap();
        match (method.as_str(), path) {
            ("GET", "/api/bootstrap") => {
                let json = format!(
                    r#"{{"summary":{},"settings":{},"lockers":{},"members":{},"backups":{},"logs":{}}}"#,
                    st.summary_json(),
                    st.settings.to_json(),
                    st.lockers_json(),
                    st.members_json(None),
                    st.backups_json(),
                    st.logs_json()
                );
                send_json(&mut stream, "200 OK", &json);
            }
            ("GET", "/api/summary") => send_json(&mut stream, "200 OK", &st.summary_json()),
            ("GET", "/api/lockers") => send_json(&mut stream, "200 OK", &st.lockers_json()),
            ("GET", "/api/members") => {
                let q = query.and_then(|qs| {
                    qs.split('&').find_map(|kv| {
                        kv.split_once('=').and_then(|(k, v)| {
                            if k == "q" {
                                Some(url_decode_simple(v))
                            } else {
                                None
                            }
                        })
                    })
                });
                send_json(&mut stream, "200 OK", &st.members_json(q.as_deref()));
            }
            ("POST", "/api/members") => {
                let p = parse_flat_json(&body);
                let name = p.get("fullName").cloned().unwrap_or_else(|| "عضو جدید".into());
                let phone = p.get("phone").cloned().unwrap_or_default();
                let gender = p.get("gender").cloned().unwrap_or_else(|| "آقا".into());
                let plan = p.get("planCode").map(|s| s.as_str()).unwrap_or("daily");
                let ins = p.get("hasInsurance").map(|s| s == "true").unwrap_or(false);
                let paid = p.get("paidToman").and_then(|v| v.parse::<i64>().ok()).unwrap_or(2_500_000);
                let disc = p.get("treatDiffAsDiscount").map(|s| s == "true").unwrap_or(false);
                let fps = p.get("fingerprints").and_then(|v| v.parse::<u32>().ok()).unwrap_or(1);
                let created = st.add_member(name, phone, gender, plan, ins, paid, disc, fps);
                send_json(&mut stream, "201 Created", &created.to_json());
            }
            ("POST", "/api/settings") => {
                let p = parse_flat_json(&body);
                if let Some(sk) = p.get("activeSkin") {
                    st.settings.active_skin = sk.clone();
                }
                if let Some(ls) = p.get("lockerSize") {
                    st.settings.locker_size = ls.clone();
                }
                if let Some(fs_val) = p.get("fontScale").and_then(|v| v.parse::<u32>().ok()) {
                    st.settings.font_scale = fs_val.clamp(85, 130);
                }
                if let Some(sw) = p.get("sidebarWidth").and_then(|v| v.parse::<u32>().ok()) {
                    st.settings.sidebar_width = sw.clamp(200, 320);
                }
                send_json(&mut stream, "200 OK", &st.settings.to_json());
            }
            ("POST", "/api/backups") => {
                let rec = st.create_verified_backup(data_dir);
                send_json(&mut stream, "201 Created", &rec.to_json());
            }
            ("GET", "/api/reports/export.csv") => {
                let csv = st.export_members_csv();
                send_response(
                    &mut stream,
                    "200 OK",
                    "text/csv; charset=utf-8",
                    csv.as_bytes(),
                );
            }
            ("POST", p) if p.starts_with("/api/lockers/") => {
                let segs: Vec<&str> = p.trim_start_matches("/api/lockers/").split('/').collect();
                let num = segs.first().and_then(|s| s.parse::<u32>().ok()).unwrap_or(0);
                let action = segs.get(1).copied().unwrap_or("");
                let res = match action {
                    "open" => st.open_locker(num),
                    "checkin" => {
                        let payload = parse_flat_json(&body);
                        let mname = payload.get("memberName").map(|s| s.as_str()).unwrap_or("");
                        st.checkin_locker(num, mname)
                    }
                    "checkout" => st.checkout_locker(num),
                    "toggle" => st.toggle_locker(num),
                    _ => Err("عملیات نامعتبر".into()),
                };
                match res {
                    Ok(msg) => send_json(
                        &mut stream,
                        "200 OK",
                        &format!(r#"{{"ok":true,"message":"{}"}}"#, json_escape(&msg)),
                    ),
                    Err(err) => send_json(
                        &mut stream,
                        "400 Bad Request",
                        &format!(r#"{{"ok":false,"error":"{}"}}"#, json_escape(&err)),
                    ),
                }
            }
            ("POST", p) if p.starts_with("/api/members/") => {
                let segs: Vec<&str> = p.trim_start_matches("/api/members/").split('/').collect();
                let mid = segs.first().and_then(|s| s.parse::<u32>().ok()).unwrap_or(0);
                let action = segs.get(1).copied().unwrap_or("");
                let res = match action {
                    "settle-debt" => st.settle_debt(mid),
                    "renew" => st.renew_member(mid),
                    "reserve-locker" => {
                        let payload = parse_flat_json(&body);
                        let lnum = payload.get("lockerNumber").and_then(|v| v.parse::<u32>().ok()).unwrap_or(1);
                        st.reserve_locker(mid, lnum)
                    },
                    "grace" => {
                        let payload = parse_flat_json(&body);
                        let days = payload.get("days").and_then(|v| v.parse::<u32>().ok()).unwrap_or(1);
                        st.grant_grace(mid, days)
                    }
                    _ => Err("عملیات نامعتبر".into()),
                };
                match res {
                    Ok(msg) => send_json(
                        &mut stream,
                        "200 OK",
                        &format!(r#"{{"ok":true,"message":"{}"}}"#, json_escape(&msg)),
                    ),
                    Err(err) => send_json(
                        &mut stream,
                        "400 Bad Request",
                        &format!(r#"{{"ok":false,"error":"{}"}}"#, json_escape(&err)),
                    ),
                }
            }
            _ => send_json(&mut stream, "404 Not Found", r#"{"error":"API route not found"}"#),
        }
        return;
    }

    // Static files from wwwroot (with SPA fallback to index.html)
    let clean_rel = path.trim_start_matches('/');
    let rel_path = if clean_rel.is_empty() || !clean_rel.contains('.') {
        "index.html"
    } else {
        clean_rel
    };
    if rel_path.contains("..") {
        send_response(&mut stream, "403 Forbidden", "text/plain", b"Forbidden");
        return;
    }
    let file_path = www_dir.join(rel_path);
    match fs::read(&file_path) {
        Ok(bytes) => {
            let ct = if rel_path.ends_with(".html") {
                "text/html; charset=utf-8"
            } else if rel_path.ends_with(".css") {
                "text/css; charset=utf-8"
            } else if rel_path.ends_with(".js") {
                "application/javascript; charset=utf-8"
            } else if rel_path.ends_with(".svg") {
                "image/svg+xml"
            } else if rel_path.ends_with(".png") {
                "image/png"
            } else {
                "application/octet-stream"
            };
            send_response(&mut stream, "200 OK", ct, &bytes);
        }
        Err(_) => send_response(&mut stream, "404 Not Found", "text/plain", b"Not Found"),
    }
}
