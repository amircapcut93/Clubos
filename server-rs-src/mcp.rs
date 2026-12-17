use crate::models::{json_escape, parse_flat_json};
use crate::store::ClubStore;
use std::path::Path;

pub fn handle_mcp_request(body: &str, store: &mut ClubStore, data_dir: &Path) -> String {
    let req = parse_flat_json(body);
    let id = req.get("id").cloned().unwrap_or_else(|| "1".to_string());
    let method = req.get("method").map(|s| s.as_str()).unwrap_or("");

    match method {
        "initialize" => format!(
            r#"{{"jsonrpc":"2.0","id":{},"result":{{"protocolVersion":"2024-11-05","serverInfo":{{"name":"clubos-rs-mcp","version":"2.0.0"}},"capabilities":{{"tools":{{}}}}}}}}"#,
            id
        ),
        "tools/list" => format!(
            r#"{{"jsonrpc":"2.0","id":{},"result":{{"tools":[
                {{"name":"get_dashboard_summary","description":"خلاصه زنده پذیرش، اعضا و ۸۴ کمد"}},
                {{"name":"list_lockers","description":"فهرست ۸۴ کمد هوشمند وای‌فای"}},
                {{"name":"open_locker","description":"باز کردن کمد با محافظ Loopback-Only"}},
                {{"name":"search_members","description":"جست‌وجوی اعضا با نرمال‌سازی ی/ک"}},
                {{"name":"list_debt_members","description":"فهرست اعضای دارای مانده بدهی"}},
                {{"name":"settle_member_debt","description":"تسویه بدهی عضو"}},
                {{"name":"grant_grace_days","description":"ثبت مهلت موقت +۱ یا +۲ روز"}},
                {{"name":"trigger_verified_backup","description":"گرفتن بکاپ تاییدشده با Mirror"}},
                {{"name":"get_brand_and_skins","description":"دریافت تنظیمات برند و پوسته فعال"}},
                {{"name":"set_active_skin","description":"تغییر آنی پوسته ظاهری برنامه"}},
                {{"name":"get_hardware_health","description":"وضعیت ۶ برد کمد و لاگ سخت‌افزار"}},
                {{"name":"list_backups","description":"فهرست بکاپ‌های تاییدشده"}}
            ]}}}}"#,
            id
        ),
        "tools/call" => {
            let params_str = req.get("params").map(|s| s.as_str()).unwrap_or("{}");
            let params = parse_flat_json(params_str);
            let tool_name = params.get("name").map(|s| s.as_str()).unwrap_or("");
            let args_str = params.get("arguments").map(|s| s.as_str()).unwrap_or("{}");
            let args = parse_flat_json(args_str);

            let result_text = match tool_name {
                "get_dashboard_summary" => store.summary_json(),
                "list_lockers" => store.lockers_json(),
                "open_locker" => {
                    let num = args.get("lockerNumber").and_then(|v| v.parse::<u32>().ok()).unwrap_or(1);
                    match store.open_locker(num) {
                        Ok(m) => format!(r#"{{"ok":true,"message":"{}"}}"#, json_escape(&m)),
                        Err(e) => format!(r#"{{"ok":false,"error":"{}"}}"#, json_escape(&e)),
                    }
                }
                "search_members" => {
                    let q = args.get("query").map(|s| s.as_str());
                    store.members_json(q)
                }
                "list_debt_members" => {
                    let items: Vec<String> = store
                        .members
                        .iter()
                        .filter(|m| m.debt_toman > 0)
                        .map(|m| m.to_json())
                        .collect();
                    format!("[{}]", items.join(","))
                }
                "settle_member_debt" => {
                    let mid = args.get("memberId").and_then(|v| v.parse::<u32>().ok()).unwrap_or(0);
                    match store.settle_debt(mid) {
                        Ok(m) => format!(r#"{{"ok":true,"message":"{}"}}"#, json_escape(&m)),
                        Err(e) => format!(r#"{{"ok":false,"error":"{}"}}"#, json_escape(&e)),
                    }
                }
                "grant_grace_days" => {
                    let mid = args.get("memberId").and_then(|v| v.parse::<u32>().ok()).unwrap_or(0);
                    let days = args.get("days").and_then(|v| v.parse::<u32>().ok()).unwrap_or(1);
                    match store.grant_grace(mid, days) {
                        Ok(m) => format!(r#"{{"ok":true,"message":"{}"}}"#, json_escape(&m)),
                        Err(e) => format!(r#"{{"ok":false,"error":"{}"}}"#, json_escape(&e)),
                    }
                }
                "trigger_verified_backup" => store.create_verified_backup(data_dir).to_json(),
                "get_brand_and_skins" => store.settings.to_json(),
                "set_active_skin" => {
                    if let Some(sk) = args.get("skinKey") {
                        store.settings.active_skin = sk.clone();
                    }
                    store.settings.to_json()
                }
                "get_hardware_health" => store.logs_json(),
                "list_backups" => store.backups_json(),
                _ => format!(r#"{{"error":"Unknown MCP tool: {}"}}"#, json_escape(tool_name)),
            };
            format!(
                r#"{{"jsonrpc":"2.0","id":{},"result":{{"content":[{{"type":"text","text":"{}"}}]}}}}"#,
                id,
                json_escape(&result_text)
            )
        }
        _ => format!(
            r#"{{"jsonrpc":"2.0","id":{},"error":{{"code":-32601,"message":"Method not found: {}"}}}}"#,
            id,
            json_escape(method)
        ),
    }
}
