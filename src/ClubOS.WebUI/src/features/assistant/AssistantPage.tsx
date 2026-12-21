import React, { useEffect, useState } from 'react';
import { Sparkles, Send, Terminal, KeyRound, Copy, Play, Save, Trash2 } from 'lucide-react';
import { apiGet, apiPost, callMcp } from '@shared/api/client';

interface AiConfigDto {
  provider: string;
  modelName: string;
  baseUrl: string;
  attachLiveContext: boolean;
  hasSavedApiKey: boolean;
}

interface McpInfoDto {
  endpointUrl: string;
  healthUrl: string;
  isRunning: boolean;
  requireAuthToken: boolean;
  configJson: string;
  toolsCount: number;
}

export const AssistantPage: React.FC = () => {
  const [tab, setTab] = useState<'chat' | 'mcp'>('chat');
  const [prompt, setPrompt] = useState('');
  const [sending, setSending] = useState(false);
  const [messages, setMessages] = useState<{ role: 'user' | 'ai'; text: string; tools?: string[] }[]>([
    { role: 'ai', text: 'سلام! دستیار هوشمند ALPHA FITNESS GYM به هسته واقعی .NET 8 و سرور MCP محلی (127.0.0.1:43880/mcp) متصل است. سوال خود را درباره کمدها، اعضا، بدهی‌ها، بیمه یا بکاپ بپرسید.' },
  ]);

  const [provider, setProvider] = useState('GoogleGemini');
  const [modelName, setModelName] = useState('gemini-2.5-flash');
  const [baseUrl, setBaseUrl] = useState('https://api.openai.com/v1');
  const [apiKey, setApiKey] = useState('');
  const [hasSavedKey, setHasSavedKey] = useState(false);
  const [attachLive, setAttachLive] = useState(true);
  const [saveNotice, setSaveNotice] = useState('');

  const [mcpTools, setMcpTools] = useState<{ name: string; description?: string }[]>([]);
  const [mcpInfo, setMcpInfo] = useState<McpInfoDto | null>(null);
  const [toolOut, setToolOut] = useState('');

  useEffect(() => {
    callMcp('tools/list')
      .then((res: any) => setMcpTools(res?.result?.tools || []))
      .catch(() => {});
    apiGet<AiConfigDto>('/api/assistant/settings')
      .then((cfg) => {
        setProvider(cfg.provider || 'GoogleGemini');
        setModelName(cfg.modelName || 'gemini-2.5-flash');
        setBaseUrl(cfg.baseUrl || 'https://api.openai.com/v1');
        setAttachLive(cfg.attachLiveContext ?? true);
        setHasSavedKey(Boolean(cfg.hasSavedApiKey));
      })
      .catch(() => {});
    apiGet<McpInfoDto>('/api/mcp/info')
      .then(setMcpInfo)
      .catch(() => {});
  }, []);

  const sendPrompt = async (text?: string) => {
    const q = (text ?? prompt).trim();
    if (!q || sending) return;
    setMessages((prev) => [...prev, { role: 'user', text: q }]);
    setPrompt('');
    setSending(true);
    try {
      const res = await apiPost<{ ok: boolean; reply?: string; usedTools?: string[] }>('/api/assistant/chat', {
        prompt: q,
      });
      setMessages((prev) => [
        ...prev,
        { role: 'ai', text: res.reply || 'پاسخی دریافت نشد.', tools: res.usedTools },
      ]);
    } catch (err: any) {
      setMessages((prev) => [...prev, { role: 'ai', text: `خطا در ارتباط با هسته دستیار: ${err?.message || err}` }]);
    } finally {
      setSending(false);
    }
  };

  const saveApiSettings = async (clearKey = false) => {
    try {
      const res = await apiPost<{ ok: boolean; hasSavedApiKey: boolean }>('/api/assistant/settings', {
        provider,
        modelName,
        baseUrl,
        attachLiveContext: attachLive,
        apiKey: clearKey ? '' : apiKey,
        clearApiKey: clearKey,
      });
      setHasSavedKey(Boolean(res.hasSavedApiKey));
      setApiKey('');
      setSaveNotice(clearKey ? 'کلید API حذف شد.' : 'تنظیمات با رمزنگاری بومی ویندوز (DPAPI) ذخیره شد ✓');
      setTimeout(() => setSaveNotice(''), 3500);
    } catch {
      setSaveNotice('خطا در ذخیره تنظیمات.');
    }
  };

  const testTool = async (name: string) => {
    setToolOut('در حال اجرا...');
    try {
      const res: any = await callMcp('tools/call', { name, arguments: {} });
      const txt = res?.result?.content?.[0]?.text || JSON.stringify(res, null, 2);
      setToolOut(txt);
    } catch (e: any) {
      setToolOut(String(e?.message || e));
    }
  };

  const copyConfig = () => {
    if (mcpInfo?.configJson && navigator.clipboard) {
      navigator.clipboard.writeText(mcpInfo.configJson);
      setSaveNotice('کد JSON اتصال MCP کپی شد ✓');
      setTimeout(() => setSaveNotice(''), 2500);
    }
  };

  return (
    <div className="flex flex-col gap-4">
      <div className="club-card p-4 bg-gradient-to-l from-club-primary/10 to-transparent flex flex-wrap items-center justify-between gap-3">
        <div>
          <div className="flex items-center gap-2 font-black text-[18px]">
            <Sparkles className="w-5 h-5 text-club-primary" />
            <span>دستیار هوشمند و سرور MCP داخلی</span>
          </div>
          <p className="text-[12px] text-club-muted mt-0.5">
            گفت‌وگوی مستقیم با هوش مصنوعی (ذخیره امن DPAPI) + سرور MCP پرسرعت برای OpenBot، Claude و Cursor
          </p>
        </div>
        <div className="flex items-center gap-2">
          <span className="px-3 py-1 rounded-full text-[11.5px] font-bold bg-club-primary/15 text-club-primary border border-club-primary/35 font-mono">
            {mcpInfo?.endpointUrl || 'http://127.0.0.1:43880/mcp'}
          </span>
        </div>
      </div>

      <div className="flex items-center gap-2 flex-wrap">
        <button
          onClick={() => setTab('chat')}
          className={`px-4 py-2 rounded-xl text-[12.5px] font-bold transition-all flex items-center gap-2 ${
            tab === 'chat' ? 'btn-primary-solid' : 'bg-club-surface border border-club-border text-club-muted hover:text-club-text'
          }`}
        >
          <Sparkles className="w-4 h-4" />
          <span>دستیار هوشمند داخلی (چت + کلید API)</span>
        </button>
        <button
          onClick={() => setTab('mcp')}
          className={`px-4 py-2 rounded-xl text-[12.5px] font-bold transition-all flex items-center gap-2 ${
            tab === 'mcp' ? 'btn-primary-solid' : 'bg-club-surface border border-club-border text-club-muted hover:text-club-text'
          }`}
        >
          <Terminal className="w-4 h-4" />
          <span>سرور MCP داخلی ({mcpTools.length} ابزار زنده)</span>
        </button>
        {saveNotice && <span className="text-[12px] font-bold text-club-primary mr-2">{saveNotice}</span>}
      </div>

      {tab === 'chat' ? (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
          <div className="lg:col-span-8 club-card p-4 flex flex-col gap-3">
            <div className="flex flex-wrap items-center gap-1.5">
              {['خلاصه امروز و کمدها', 'لیست بدهکاران و منقضی‌ها', 'تحلیل درآمد و بیمه ۳۰ روزه', 'وضعیت آخرین بکاپ SQL'].map((chip) => (
                <button
                  key={chip}
                  onClick={() => sendPrompt(chip)}
                  disabled={sending}
                  className="px-2.5 py-1 rounded-full text-[11.5px] font-bold bg-club-bg/80 border border-club-border hover:border-club-primary/50 text-club-text"
                >
                  {chip}
                </button>
              ))}
            </div>

            <div className="h-80 overflow-y-auto flex flex-col gap-2.5 p-2.5 rounded-xl bg-club-bg/55 border border-club-border">
              {messages.map((m, i) => (
                <div
                  key={i}
                  className={`max-w-[88%] px-3.5 py-2.5 rounded-xl text-[12.5px] leading-relaxed whitespace-pre-wrap ${
                    m.role === 'user'
                      ? 'self-start bg-club-primary/15 border border-club-primary/35 text-club-text'
                      : 'self-end bg-club-surface2 border border-club-border text-club-text'
                  }`}
                >
                  {m.text}
                  {m.tools && m.tools.length > 0 && (
                    <div className="flex flex-wrap gap-1 mt-2">
                      {m.tools.map((tl) => (
                        <span key={tl} className="px-2 py-0.5 rounded-full text-[10px] font-mono bg-club-secondary/15 text-club-secondary">
                          {tl}
                        </span>
                      ))}
                    </div>
                  )}
                </div>
              ))}
            </div>

            <div className="flex items-center gap-2">
              <input
                value={prompt}
                onChange={(e) => setPrompt(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && sendPrompt()}
                disabled={sending}
                placeholder="سوال خود را درباره آمار زنده باشگاه بپرسید..."
                className="flex-1 px-3 py-2.5 rounded-xl bg-club-bg border border-club-border text-[13px] outline-none focus:border-club-primary"
              />
              <button
                onClick={() => sendPrompt()}
                disabled={sending || !prompt.trim()}
                className="btn-primary-solid px-4 py-2.5 rounded-xl flex items-center gap-1.5 text-[12.5px]"
              >
                <Send className="w-4 h-4" />
                <span>{sending ? '...' : 'ارسال'}</span>
              </button>
            </div>
          </div>

          <div className="lg:col-span-4 club-card p-4 flex flex-col gap-3">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <KeyRound className="w-4 h-4 text-club-secondary" />
              <span>تنظیمات هوش مصنوعی و کلید API</span>
            </div>
            <div className="rounded-xl bg-club-secondary/10 border border-club-secondary/30 p-3 text-[11.5px] text-club-secondary leading-relaxed">
              کلید API فقط با رمزنگاری بومی ویندوز (<strong>DPAPI</strong>) ذخیره می‌شود و هرگز در دیتابیس متنی قرار نمی‌گیرد.
            </div>
            <div>
              <label className="text-[11.5px] text-club-muted font-bold">سرویس هوش مصنوعی</label>
              <select
                value={provider}
                onChange={(e) => setProvider(e.target.value)}
                className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[12.5px]"
              >
                <option value="GoogleGemini">Google Gemini API</option>
                <option value="OpenAiCompatible">OpenAI / OpenRouter / DeepSeek / Ollama</option>
                <option value="OfflineLocal">حالت آفلاین داخلی (فقط MCP بدون API)</option>
              </select>
            </div>
            <div>
              <label className="text-[11.5px] text-club-muted font-bold">نام مدل</label>
              <input
                value={modelName}
                onChange={(e) => setModelName(e.target.value)}
                className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[12.5px] font-mono"
              />
            </div>
            {provider === 'OpenAiCompatible' && (
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">آدرس Base URL</label>
                <input
                  dir="ltr"
                  value={baseUrl}
                  onChange={(e) => setBaseUrl(e.target.value)}
                  className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[12px] font-mono"
                />
              </div>
            )}
            {provider !== 'OfflineLocal' && (
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">
                  {hasSavedKey ? 'کلید API (ذخیره شده — برای تغییر وارد کنید)' : 'کلید API'}
                </label>
                <input
                  type="password"
                  dir="ltr"
                  value={apiKey}
                  onChange={(e) => setApiKey(e.target.value)}
                  placeholder={hasSavedKey ? '••••••••••••••••' : 'AIza... یا sk-...'}
                  className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[12px] font-mono"
                />
              </div>
            )}
            <label className="flex items-center gap-2 text-[12px] font-bold cursor-pointer">
              <input type="checkbox" checked={attachLive} onChange={(e) => setAttachLive(e.target.checked)} />
              <span>ارسال خودکار داده‌های زنده باشگاه (از MCP)</span>
            </label>
            <div className="flex items-center gap-2">
              <button
                onClick={() => saveApiSettings(false)}
                className="btn-primary-solid flex-1 py-2 rounded-xl text-[12.5px] flex items-center justify-center gap-1.5"
              >
                <Save className="w-4 h-4" />
                <span>ذخیره امن</span>
              </button>
              {hasSavedKey && (
                <button
                  onClick={() => saveApiSettings(true)}
                  className="px-3 py-2 rounded-xl border border-club-danger/40 text-club-danger text-[12px] font-bold flex items-center gap-1"
                >
                  <Trash2 className="w-3.5 h-3.5" />
                  <span>حذف کلید</span>
                </button>
              )}
            </div>
          </div>
        </div>
      ) : (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
          <div className="lg:col-span-5 club-card p-4 flex flex-col gap-3">
            <div className="flex items-center justify-between">
              <span className="font-black text-[14px]">کد اتصال JSON (OpenBot / Claude / Cursor)</span>
              <button
                onClick={copyConfig}
                className="px-2.5 py-1 rounded-lg bg-club-primary/15 text-club-primary text-[11.5px] font-bold flex items-center gap-1"
              >
                <Copy className="w-3.5 h-3.5" />
                <span>کپی</span>
              </button>
            </div>
            <pre dir="ltr" className="p-3 rounded-xl bg-club-bg border border-club-border text-[11.5px] font-mono overflow-x-auto text-left">
              {mcpInfo?.configJson || '{\n  "url": "http://127.0.0.1:43880/mcp"\n}'}
            </pre>
            {toolOut && (
              <div>
                <div className="text-[11.5px] font-bold text-club-muted mb-1">خروجی تست زنده ابزار:</div>
                <pre dir="ltr" className="p-3 rounded-xl bg-club-bg border border-club-border text-[11px] font-mono max-h-56 overflow-auto text-left">
                  {toolOut}
                </pre>
              </div>
            )}
          </div>

          <div className="lg:col-span-7 club-card p-4">
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
              {mcpTools.map((t) => (
                <div key={t.name} className="rounded-xl bg-club-bg/70 border border-club-border p-3 flex flex-col justify-between gap-2">
                  <div>
                    <div className="font-mono text-[12px] font-bold text-club-primary">{t.name}</div>
                    <div className="text-[11.5px] text-club-muted mt-1">{t.description || 'ابزار زنده MCP'}</div>
                  </div>
                  <button
                    onClick={() => testTool(t.name)}
                    className="self-start px-2.5 py-1 rounded-lg border border-club-border hover:border-club-primary/60 text-[11px] font-bold flex items-center gap-1"
                  >
                    <Play className="w-3 h-3" />
                    <span>تست زنده</span>
                  </button>
                </div>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  );
};
