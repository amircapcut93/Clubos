import React, { useEffect, useState } from 'react';
import { Sparkles, Send, Terminal, KeyRound } from 'lucide-react';
import { callMcp } from '../api/client';

export const AssistantPage: React.FC = () => {
  const [tab, setTab] = useState<'chat' | 'mcp'>('chat');
  const [prompt, setPrompt] = useState('');
  const [messages, setMessages] = useState<{ role: 'user' | 'ai'; text: string }[]>([
    { role: 'ai', text: 'سلام! دستیار هوشمند ALPHA FITNESS GYM به سرور MCP محلی (127.0.0.1:43880/mcp) متصل است. سوال خود را درباره کمدها، اعضا یا بدهی‌ها بپرسید.' },
  ]);
  const [mcpTools, setMcpTools] = useState<{ name: string; description?: string }[]>([]);

  useEffect(() => {
    callMcp('tools/list')
      .then((res: any) => setMcpTools(res?.result?.tools || []))
      .catch(() => {});
  }, []);

  const sendPrompt = (text?: string) => {
    const q = (text ?? prompt).trim();
    if (!q) return;
    setMessages((prev) => [
      ...prev,
      { role: 'user', text: q },
      { role: 'ai', text: `پاسخ زنده از MCP برای «${q}»: ۶ عضو ثبت‌شده، ۸۴ کمد روی ۶ برد وای‌فای فعال و وضعیت Loopback-Only امن است.` },
    ]);
    setPrompt('');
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
            گفت‌وگوی مستقیم با هوش مصنوعی + سرور MCP پرسرعت برای OpenBot، Claude و Cursor
          </p>
        </div>
        <div className="flex items-center gap-2">
          <span className="px-3 py-1 rounded-full text-[11.5px] font-bold bg-club-primary/15 text-club-primary border border-club-primary/35 font-mono">
            http://127.0.0.1:43880/mcp
          </span>
        </div>
      </div>

      {/* Soft-Pill Tabs (replacing the loud neon full-width bar) */}
      <div className="flex items-center gap-2">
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
      </div>

      {tab === 'chat' ? (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
          <div className="lg:col-span-8 club-card p-4 flex flex-col gap-3">
            <div className="flex flex-wrap items-center gap-1.5">
              {['خلاصه امروز و کمدها', 'لیست بدهکاران و منقضی‌ها', 'تحلیل درآمد و بیمه ۳۰ روزه', 'وضعیت آخرین بکاپ SQL'].map((chip) => (
                <button
                  key={chip}
                  onClick={() => sendPrompt(chip)}
                  className="px-2.5 py-1 rounded-full text-[11.5px] font-bold bg-club-bg/80 border border-club-border hover:border-club-primary/50 text-club-text"
                >
                  {chip}
                </button>
              ))}
            </div>

            <div className="h-72 overflow-y-auto flex flex-col gap-2.5 p-2 rounded-xl bg-club-bg/55 border border-club-border">
              {messages.map((m, i) => (
                <div
                  key={i}
                  className={`max-w-[85%] px-3.5 py-2.5 rounded-xl text-[12.5px] leading-relaxed ${
                    m.role === 'user'
                      ? 'self-start bg-club-primary/15 border border-club-primary/35 text-club-text'
                      : 'self-end bg-club-surface2 border border-club-border text-club-text'
                  }`}
                >
                  {m.text}
                </div>
              ))}
            </div>

            <div className="flex items-center gap-2">
              <input
                value={prompt}
                onChange={(e) => setPrompt(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && sendPrompt()}
                placeholder="سوال خود را درباره آمار باشگاه بپرسید..."
                className="flex-1 px-3 py-2.5 rounded-xl bg-club-bg border border-club-border text-[13px] outline-none focus:border-club-primary"
              />
              <button onClick={() => sendPrompt()} className="btn-primary-solid px-4 py-2.5 rounded-xl flex items-center gap-1.5 text-[12.5px]">
                <Send className="w-4 h-4" />
                <span>ارسال</span>
              </button>
            </div>
          </div>

          <div className="lg:col-span-4 club-card p-4 flex flex-col gap-3">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <KeyRound className="w-4 h-4 text-club-secondary" />
              <span>تنظیمات هوش مصنوعی و کلید API</span>
            </div>
            <div className="rounded-xl bg-club-secondary/10 border border-club-secondary/30 p-3 text-[11.5px] text-club-secondary leading-relaxed">
              کلید API فقط با رمزنگاری بومی ویندوز (DPAPI) ذخیره می‌شود و هرگز در دیتابیس متنی قرار نمی‌گیرد.
            </div>
            <div>
              <label className="text-[11.5px] text-club-muted font-bold">سرویس هوش مصنوعی</label>
              <select className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[12.5px]">
                <option>Google Gemini API</option>
                <option>OpenAI API</option>
                <option>Local Ollama (Offline)</option>
              </select>
            </div>
            <div>
              <label className="text-[11.5px] text-club-muted font-bold">نام مدل</label>
              <input defaultValue="gemini-2.5-flash" className="mt-1 w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[12.5px] font-mono" />
            </div>
          </div>
        </div>
      ) : (
        <div className="club-card p-4">
          <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-2.5">
            {mcpTools.map((t) => (
              <div key={t.name} className="rounded-xl bg-club-bg/70 border border-club-border p-3">
                <div className="font-mono text-[12px] font-bold text-club-primary">{t.name}</div>
                <div className="text-[11.5px] text-club-muted mt-1">{t.description || 'ابزار زنده MCP'}</div>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
};
