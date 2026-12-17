import React, { useEffect, useRef, useState } from 'react';
import {
  Sparkles,
  Send,
  Terminal,
  KeyRound,
  Copy,
  Play,
  Save,
  Trash2,
  ShieldCheck,
  Eye,
  EyeOff,
  Wifi,
  Network,
  FlaskConical,
  Wrench,
  FileText,
  Download,
  Paperclip,
  X,
} from 'lucide-react';
import { apiGet, apiPost, callMcp, faNum } from '../api/client';
import type { AssistantGeneratedReport, HardwareAutoDiagnosticReport } from '../types/clubos';
import { cn } from '../utils/cn';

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

interface ChatItem {
  role: 'user' | 'ai';
  text: string;
  tools?: string[];
  report?: AssistantGeneratedReport | null;
  attachedName?: string;
}

export const AssistantPage: React.FC = () => {
  const [tab, setTab] = useState<'chat' | 'mcp'>('chat');
  const [prompt, setPrompt] = useState('');
  const [sending, setSending] = useState(false);
  const [messages, setMessages] = useState<ChatItem[]>([
    {
      role: 'ai',
      text:
        'سلام! من مهندس هوشمند و دستیار عملیاتی **ALPHA FITNESS GYM (ClubOS)** هستم.\n' +
        'به هسته .NET 8، دیتابیس `ClubOS_Dev`، ۱۵ ابزار MCP و توپولوژی **دو مودم هم‌زمان** (Wi-Fi برای اینترنت و AI، کابل LAN برای کمدها و دستگاه‌های `.101` / `.102` و `.201`–`.206`) اشراف کامل دارم.\n\n' +
        'می‌توانید مشکل را بگویید، دستور تست و عیب‌یابی بدهید، فایل لاگ پیوست کنید یا مستقیماً خروجی فایل گزارش بگیرید.',
    },
  ]);

  const [provider, setProvider] = useState('GoogleGemini');
  const [modelName, setModelName] = useState('gemini-2.5-flash');
  const [baseUrl, setBaseUrl] = useState('https://api.openai.com/v1');
  const [apiKey, setApiKey] = useState('');
  const [hasSavedKey, setHasSavedKey] = useState(false);
  const [attachLive, setAttachLive] = useState(true);
  const [saveNotice, setSaveNotice] = useState('');

  const [hwDiag, setHwDiag] = useState<HardwareAutoDiagnosticReport | null>(null);
  const [attachedFile, setAttachedFile] = useState<{ name: string; content: string } | null>(null);
  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const chatEndRef = useRef<HTMLDivElement | null>(null);

  const [mcpTools, setMcpTools] = useState<{ name: string; description?: string }[]>([]);
  const [mcpInfo, setMcpInfo] = useState<McpInfoDto | null>(null);
  const [toolOut, setToolOut] = useState('');
  const [activeToolName, setActiveToolName] = useState('');
  const [revealToken, setRevealToken] = useState(false);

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
    apiGet<HardwareAutoDiagnosticReport>('/api/hardware/auto-setup/status')
      .then(setHwDiag)
      .catch(() => {});
  }, []);

  useEffect(() => {
    chatEndRef.current?.scrollIntoView({ behavior: 'smooth', block: 'end' });
  }, [messages, sending]);

  const renderFormattedChatText = (text: string) => {
    const parts = text.split(/(\*\*[^*]+\*\*|`[^`]+`)/g);
    return parts.map((part, idx) => {
      if (part.startsWith('**') && part.endsWith('**') && part.length > 4) {
        return (
          <strong key={idx} className="font-black text-club-text">
            {part.slice(2, -2)}
          </strong>
        );
      }
      if (part.startsWith('`') && part.endsWith('`') && part.length > 2) {
        return (
          <code
            key={idx}
            dir="ltr"
            className="inline-block px-1.5 py-0.2 rounded bg-club-recessed border border-club-border/70 font-mono text-[11px] text-sky-300 mx-0.5"
          >
            {part.slice(1, -1)}
          </code>
        );
      }
      return <React.Fragment key={idx}>{part}</React.Fragment>;
    });
  };

  const downloadReportFile = (rep: AssistantGeneratedReport) => {
    const bom = '\uFEFF';
    const blob = new Blob([bom + rep.content], { type: 'text/markdown;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = rep.fileName || 'ClubOS_Diagnostic_Report.md';
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
    setSaveNotice(`فایل گزارش «${rep.fileName}» دانلود شد و در پوشه exports نیز ذخیره است.`);
    setTimeout(() => setSaveNotice(''), 3800);
  };

  const handleAttachFile = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    try {
      const txt = await file.text();
      setAttachedFile({
        name: file.name,
        content: txt.slice(0, 32000),
      });
    } catch {
      setSaveNotice('خطا در خواندن فایل پیوستی.');
      setTimeout(() => setSaveNotice(''), 3000);
    } finally {
      e.target.value = '';
    }
  };

  const sendPrompt = async (text?: string, quickAction?: string) => {
    const q = (text ?? prompt).trim();
    if ((!q && !quickAction) || sending) return;

    const historySnapshot = messages
      .filter((m) => !m.attachedName)
      .slice(-8)
      .map((m) => ({
        role: m.role === 'user' ? 'user' : 'assistant',
        content: m.text,
      }));

    const userLabel = q || 'اجرای دستور عیب‌یابی و گزارش خودکار';
    setMessages((prev) => [
      ...prev,
      { role: 'user', text: userLabel, attachedName: attachedFile?.name },
    ]);
    if (!text) setPrompt('');
    const currentAttachment = attachedFile;
    setAttachedFile(null);
    setSending(true);
    try {
      const res = await apiPost<{
        ok: boolean;
        reply?: string;
        usedTools?: string[];
        generatedReport?: AssistantGeneratedReport | null;
      }>('/api/assistant/chat', {
        prompt: q,
        quickAction: quickAction || '',
        history: historySnapshot,
        attachedFileName: currentAttachment?.name || '',
        attachedFileContent: currentAttachment?.content || '',
      });
      setMessages((prev) => [
        ...prev,
        {
          role: 'ai',
          text: res.reply || 'پاسخی دریافت نشد.',
          tools: res.usedTools,
          report: res.generatedReport || null,
        },
      ]);
      apiGet<HardwareAutoDiagnosticReport>('/api/hardware/auto-setup/status')
        .then(setHwDiag)
        .catch(() => {});
    } catch (err: any) {
      setMessages((prev) => [
        ...prev,
        { role: 'ai', text: `خطا در ارتباط با دستیار: ${err?.message || err}` },
      ]);
    } finally {
      setSending(false);
    }
  };

  const runDirectExportReport = async () => {
    if (sending) return;
    await sendPrompt('تست کامل سیستم و عیب‌یابی دو مودم را اجرا کن، ایرادات نرم‌افزاری ایمن را برطرف کن و فایل گزارش کامل بساز.', 'repair_and_report');
  };

  const saveApiSettings = async (clearKey = false) => {
    try {
      const res = await apiPost<{ ok: boolean; hasSavedApiKey: boolean }>(
        '/api/assistant/settings',
        {
          provider,
          modelName,
          baseUrl,
          attachLiveContext: attachLive,
          apiKey: clearKey ? '' : apiKey,
          clearApiKey: clearKey,
        }
      );
      setHasSavedKey(Boolean(res.hasSavedApiKey));
      setApiKey('');
      setSaveNotice(
        clearKey ? 'کلید API با موفقیت حذف شد.' : 'تنظیمات با رمزنگاری ویندوز (DPAPI) ذخیره شد.'
      );
      setTimeout(() => setSaveNotice(''), 3500);
    } catch {
      setSaveNotice('خطا در ذخیره تنظیمات.');
    }
  };

  const testTool = async (name: string) => {
    setActiveToolName(name);
    setToolOut('در حال اجرای ابزار روی هسته .NET 8...');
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
      setSaveNotice('پیکربندی JSON سرور MCP در کلیپ‌بورد کپی شد.');
      setTimeout(() => setSaveNotice(''), 2500);
    }
  };

  return (
    <div className="flex flex-col gap-4 max-w-[1800px] mx-auto">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-[19px] font-black tracking-tight flex items-center gap-2">
            <Sparkles className="w-5 h-5 text-club-primary" />
            <span>دستیار مهندس هوشمند و عیب‌یاب ClubOS</span>
          </h1>
          <p className="text-[11.5px] text-club-muted mt-0.5">
            آگاه به توپولوژی دو مودم (Wi-Fi اینترنت / LAN سخت‌افزار) • اجرای تست خودکار • رفع مشکل و تولید فایل گزارش
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            data-assistant-export-report
            disabled={sending}
            onClick={runDirectExportReport}
            className="hw-btn-primary h-9 px-3.5 text-[12px] inline-flex items-center gap-1.5 disabled:opacity-50"
          >
            <FileText className="w-3.5 h-3.5" />
            <span>{sending ? 'در حال تست و تولید...' : 'اجرای تست و خروجی فایل گزارش'}</span>
          </button>
          <span
            dir="ltr"
            className="px-3 py-1.5 rounded-xl bg-club-recessed border border-club-border text-[11.5px] font-mono font-bold text-club-primary inline-flex items-center gap-2"
          >
            <span
              className={cn(
                'w-2 h-2 rounded-full',
                mcpInfo?.isRunning !== false ? 'bg-emerald-400 animate-pulse' : 'bg-rose-400'
              )}
            />
            {mcpInfo?.endpointUrl || 'http://127.0.0.1:43880/mcp'}
          </span>
        </div>
      </div>

      {/* Live Dual-Modem & Hardware Situational Awareness Strip */}
      {hwDiag && (
        <div className="hw-panel px-4 py-2.5 flex flex-wrap items-center justify-between gap-2 text-[11.5px]">
          <div className="flex flex-wrap items-center gap-2">
            <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-sky-500/12 border border-sky-500/30 text-sky-300 font-bold tnum">
              <Wifi className="w-3.5 h-3.5 text-sky-400" />
              <span>اینترنت AI: {hwDiag.internetModemNic || 'Wi-Fi'}</span>
            </span>
            <span className="inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg bg-emerald-500/12 border border-emerald-500/30 text-emerald-300 font-bold tnum">
              <Network className="w-3.5 h-3.5 text-emerald-400" />
              <span>شبکه دستگاه‌ها: {hwDiag.hardwareModemNic || hwDiag.localBindIp || 'LAN'}</span>
            </span>
            <span
              className={cn(
                'inline-flex items-center gap-1.5 px-2.5 py-1 rounded-lg border font-bold tnum',
                hwDiag.allowNonLoopbackHardware
                  ? 'bg-emerald-500/12 border-emerald-500/30 text-emerald-300'
                  : 'bg-amber-500/12 border-amber-500/30 text-club-warning'
              )}
            >
              <ShieldCheck className="w-3.5 h-3.5" />
              <span>{hwDiag.allowNonLoopbackHardware ? 'حالت زنده باشگاه' : 'حالت ایزوله 127.0.0.1'}</span>
            </span>
          </div>
          <div className="text-[11px] text-club-muted font-bold tnum">
            {hwDiag.listenerRunning ? `شنودگر .101/.102 فعال (${hwDiag.listenerBoundAddress})` : 'شنودگر متوقف'}
          </div>
        </div>
      )}

      {/* Mode Switch + Feedback */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="hw-recessed p-1 rounded-xl inline-flex items-center gap-1">
          <button
            type="button"
            onClick={() => setTab('chat')}
            className={cn(
              'px-3.5 py-2 rounded-lg text-[12px] font-extrabold inline-flex items-center gap-2 transition-colors',
              tab === 'chat'
                ? 'bg-club-text text-club-surface'
                : 'text-club-muted hover:text-club-text'
            )}
          >
            <Sparkles className="w-3.5 h-3.5" />
            <span>کنسول چت هوشمند</span>
          </button>
          <button
            type="button"
            onClick={() => setTab('mcp')}
            className={cn(
              'px-3.5 py-2 rounded-lg text-[12px] font-extrabold inline-flex items-center gap-2 transition-colors tnum',
              tab === 'mcp'
                ? 'bg-club-text text-club-surface'
                : 'text-club-muted hover:text-club-text'
            )}
          >
            <Terminal className="w-3.5 h-3.5" />
            <span>ابزارهای زنده MCP ({faNum(mcpTools.length || mcpInfo?.toolsCount || 15)})</span>
          </button>
        </div>

        {saveNotice && (
          <div className="px-3 py-1.5 rounded-xl bg-emerald-500/15 border border-emerald-500/35 text-emerald-400 text-[12px] font-bold">
            {saveNotice}
          </div>
        )}
      </div>

      {tab === 'chat' ? (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
          {/* Chat Panel */}
          <div className="lg:col-span-8 hw-panel p-4 flex flex-col gap-3">
            <div className="flex flex-wrap items-center gap-1.5">
              {[
                { label: 'تست کامل سیستم و دو مودم', action: 'run_tests', icon: FlaskConical },
                { label: 'عیب‌یابی شبکه و سخت‌افزار', action: 'diagnose_hardware', icon: Network },
                { label: 'رفع مشکل خودکار + فایل گزارش', action: 'repair_and_report', icon: Wrench },
              ].map((btn) => {
                const Icon = btn.icon;
                return (
                  <button
                    key={btn.action}
                    type="button"
                    onClick={() => sendPrompt(btn.label, btn.action)}
                    disabled={sending}
                    className="px-3 py-1.5 rounded-lg text-[11.5px] font-extrabold bg-club-primary/12 border border-club-primary/35 hover:bg-club-primary/20 text-club-primary transition-colors inline-flex items-center gap-1.5"
                  >
                    <Icon className="w-3.5 h-3.5" />
                    <span>{btn.label}</span>
                  </button>
                );
              })}
              {[
                'خلاصه امروز و وضعیت کمدها',
                'لیست بدهکاران و اشتراک‌های منقضی',
                'وضعیت آخرین بکاپ SQL',
              ].map((chip) => (
                <button
                  key={chip}
                  type="button"
                  onClick={() => sendPrompt(chip)}
                  disabled={sending}
                  className="px-3 py-1.5 rounded-lg text-[11.5px] font-bold bg-club-recessed border border-club-border hover:border-club-primary/50 text-club-text transition-colors"
                >
                  {chip}
                </button>
              ))}
            </div>

            <div className="h-[370px] overflow-y-auto flex flex-col gap-3 p-3.5 rounded-xl hw-recessed">
              {messages.map((m, i) => (
                <div
                  key={i}
                  className={cn(
                    'max-w-[90%] px-4 py-3 rounded-xl text-[12.5px] leading-relaxed whitespace-pre-wrap border',
                    m.role === 'user'
                      ? 'self-start bg-club-primary/14 border-club-primary/35 text-club-text font-semibold'
                      : 'self-end bg-club-surface border-club-border text-club-text'
                  )}
                >
                  {m.attachedName && (
                    <div className="mb-1.5 inline-flex items-center gap-1 px-2 py-0.5 rounded bg-sky-500/15 border border-sky-500/30 text-[10.5px] text-sky-300 font-bold">
                      <Paperclip className="w-3 h-3" />
                      <span>فایل پیوست: {m.attachedName}</span>
                    </div>
                  )}
                  <div>{renderFormattedChatText(m.text)}</div>

                  {m.report && (
                    <div className="mt-3 p-3 rounded-xl border border-emerald-500/35 bg-emerald-500/10 flex flex-wrap items-center justify-between gap-2">
                      <div className="flex flex-col gap-0.5">
                        <div className="text-[12px] font-black text-emerald-300 flex items-center gap-1.5">
                          <FileText className="w-3.5 h-3.5" />
                          <span dir="ltr">{m.report.fileName}</span>
                        </div>
                        <div className="text-[10.5px] text-club-muted font-mono" dir="ltr">
                          {m.report.filePath}
                        </div>
                      </div>
                      <button
                        type="button"
                        data-download-report
                        onClick={() => downloadReportFile(m.report!)}
                        className="h-8 px-3 rounded-lg bg-emerald-500 text-slate-950 font-black text-[11.5px] inline-flex items-center gap-1.5 hover:bg-emerald-400 transition-colors"
                      >
                        <Download className="w-3.5 h-3.5" />
                        <span>دانلود فایل گزارش (.md)</span>
                      </button>
                    </div>
                  )}

                  {m.tools && m.tools.length > 0 && (
                    <div className="flex flex-wrap gap-1.5 mt-2 pt-2 border-t border-club-border/60">
                      {m.tools.map((tl) => (
                        <span
                          key={tl}
                          className="px-2 py-0.5 rounded bg-sky-500/15 border border-sky-500/30 text-[10.5px] font-mono text-sky-400"
                        >
                          {tl}
                        </span>
                      ))}
                    </div>
                  )}
                </div>
              ))}
              <div ref={chatEndRef} />
            </div>

            {attachedFile && (
              <div className="px-3 py-1.5 rounded-lg bg-sky-500/10 border border-sky-500/30 text-[11.5px] text-sky-300 flex items-center justify-between gap-2">
                <div className="flex items-center gap-1.5 font-bold">
                  <Paperclip className="w-3.5 h-3.5" />
                  <span>فایل آماده ارسال برای تحلیل: {attachedFile.name}</span>
                </div>
                <button
                  type="button"
                  onClick={() => setAttachedFile(null)}
                  className="p-0.5 rounded hover:bg-sky-500/20"
                  title="حذف فایل پیوست"
                >
                  <X className="w-3.5 h-3.5" />
                </button>
              </div>
            )}

            <div className="flex items-center gap-2">
              <input
                ref={fileInputRef}
                type="file"
                accept=".txt,.log,.json,.md,.csv"
                className="hidden"
                onChange={handleAttachFile}
              />
              <button
                type="button"
                onClick={() => fileInputRef.current?.click()}
                disabled={sending}
                title="آپلود و پیوست فایل لاگ یا گزارش برای تحلیل هوشمند"
                className="hw-recessed h-10 px-3 rounded-xl border border-club-border hover:border-club-primary/60 text-club-text inline-flex items-center gap-1.5 text-[11.5px] font-bold shrink-0"
              >
                <Paperclip className="w-4 h-4 text-club-secondary" />
                <span className="hidden sm:inline">آپلود فایل</span>
              </button>
              <input
                value={prompt}
                onChange={(e) => setPrompt(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && sendPrompt()}
                disabled={sending}
                placeholder="مشکل را شرح دهید یا بنویسید: تست کامل بگیر و فایل گزارش بساز..."
                className="hw-recessed flex-1 px-3.5 h-10 rounded-xl text-[12.5px] outline-none focus:border-club-primary"
              />
              <button
                type="button"
                onClick={() => sendPrompt()}
                disabled={sending || (!prompt.trim() && !attachedFile)}
                className="hw-btn-primary h-10 px-4 inline-flex items-center gap-1.5 text-[12.5px]"
              >
                <Send className="w-4 h-4" />
                <span>{sending ? 'در حال اجرا...' : 'ارسال'}</span>
              </button>
            </div>
          </div>

          {/* Model & DPAPI Key Configuration */}
          <div className="lg:col-span-4 hw-panel p-4 flex flex-col gap-3">
            <div className="flex items-center gap-2 font-black text-[14px]">
              <KeyRound className="w-4 h-4 text-club-secondary" />
              <span>پیکربندی مدل و کلید امن (DPAPI)</span>
            </div>

            <div className="rounded-xl bg-sky-500/10 border border-sky-500/30 p-3 text-[11.5px] text-sky-300 leading-relaxed flex items-start gap-2">
              <ShieldCheck className="w-4 h-4 shrink-0 mt-0.5" />
              <span>
                کلید API با رمزنگاری سخت‌افزاری ویندوز (DPAPI) ذخیره می‌شود و هرگز به‌صورت متن باز نگه‌داری نمی‌شود.
              </span>
            </div>

            <div>
              <label className="text-[11.5px] text-club-muted font-bold">سرویس ارائه‌دهنده</label>
              <select
                value={provider}
                onChange={(e) => setProvider(e.target.value)}
                className="hw-recessed mt-1 w-full px-3 h-9 rounded-xl text-[12px] font-bold text-right outline-none"
              >
                <option value="GoogleGemini">Google Gemini API</option>
                <option value="OpenAiCompatible">OpenAI / OpenRouter / DeepSeek / Ollama</option>
                <option value="OfflineLocal">حالت آفلاین داخلی (فقط داده‌های MCP)</option>
              </select>
            </div>

            <div>
              <label className="text-[11.5px] text-club-muted font-bold">نام مدل</label>
              <input
                dir="ltr"
                value={modelName}
                onChange={(e) => setModelName(e.target.value)}
                className="hw-recessed mt-1 w-full px-3 h-9 rounded-xl text-[12px] font-mono text-left outline-none"
              />
            </div>

            {provider === 'OpenAiCompatible' && (
              <div>
                <label className="text-[11.5px] text-club-muted font-bold">آدرس Base URL</label>
                <input
                  dir="ltr"
                  value={baseUrl}
                  onChange={(e) => setBaseUrl(e.target.value)}
                  className="hw-recessed mt-1 w-full px-3 h-9 rounded-xl text-[12px] font-mono text-left outline-none"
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
                  className="hw-recessed mt-1 w-full px-3 h-9 rounded-xl text-[12px] font-mono text-left outline-none"
                />
              </div>
            )}

            <label className="flex items-center gap-2 text-[12px] font-bold cursor-pointer py-1">
              <input
                type="checkbox"
                checked={attachLive}
                onChange={(e) => setAttachLive(e.target.checked)}
                className="rounded"
              />
              <span>ارسال خودکار داده‌های زنده باشگاه (MCP Context)</span>
            </label>

            <div className="flex items-center gap-2 pt-1">
              <button
                type="button"
                onClick={() => saveApiSettings(false)}
                className="hw-btn-primary flex-1 h-9 text-[12px] inline-flex items-center justify-center gap-1.5"
              >
                <Save className="w-3.5 h-3.5" />
                <span>ذخیره امن</span>
              </button>
              {hasSavedKey && (
                <button
                  type="button"
                  onClick={() => saveApiSettings(true)}
                  className="h-9 px-3 rounded-xl border border-rose-500/40 bg-rose-500/10 text-rose-400 text-[11.5px] font-bold inline-flex items-center gap-1"
                >
                  <Trash2 className="w-3.5 h-3.5" />
                  <span>حذف</span>
                </button>
              )}
            </div>
          </div>
        </div>
      ) : (
        <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
          {/* Config + Live Output */}
          <div className="lg:col-span-5 hw-panel p-4 flex flex-col gap-3">
            <div className="flex items-center justify-between">
              <span className="font-black text-[13.5px]">پیکربندی اتصال JSON-RPC (کلاینت‌های خارجی)</span>
              <div className="flex items-center gap-1.5">
                <button
                  type="button"
                  onClick={() => setRevealToken((v) => !v)}
                  className="hw-btn-ghost px-2.5 py-1 text-[11px] inline-flex items-center gap-1"
                >
                  {revealToken ? <EyeOff className="w-3.5 h-3.5" /> : <Eye className="w-3.5 h-3.5" />}
                  <span>{revealToken ? 'مخفی' : 'نمایش توکن'}</span>
                </button>
                <button
                  type="button"
                  onClick={copyConfig}
                  className="hw-btn-ghost px-2.5 py-1 text-[11px] inline-flex items-center gap-1"
                >
                  <Copy className="w-3.5 h-3.5 text-club-primary" />
                  <span>کپی</span>
                </button>
              </div>
            </div>

            <pre
              dir="ltr"
              className="p-3 rounded-xl hw-recessed text-[11px] font-mono overflow-x-auto text-left text-emerald-300"
            >
              {(() => {
                const rawCfg = mcpInfo?.configJson || '{\n  "url": "http://127.0.0.1:43880/mcp"\n}';
                return revealToken
                  ? rawCfg
                  : rawCfg.replace(/Bearer\s+[^\s"]+/g, 'Bearer ••••••••••••••••');
              })()}
            </pre>

            {toolOut && (
              <div>
                <div className="text-[11px] font-extrabold text-club-muted mb-1 flex items-center justify-between">
                  <span>خروجی زنده ابزار:</span>
                  <span className="font-mono text-club-primary">{activeToolName}</span>
                </div>
                <pre
                  dir="ltr"
                  className="p-3 rounded-xl hw-recessed text-[11px] font-mono max-h-64 overflow-auto text-left text-sky-300"
                >
                  {toolOut}
                </pre>
              </div>
            )}
          </div>

          {/* 12 Live MCP Tools Grid */}
          <div className="lg:col-span-7 hw-panel p-4">
            <div className="grid grid-cols-1 sm:grid-cols-2 gap-2.5">
              {mcpTools.map((t) => (
                <div
                  key={t.name}
                  className="rounded-xl bg-club-recessed border border-club-border p-3 flex flex-col justify-between gap-2.5"
                >
                  <div>
                    <div className="font-mono text-[12px] font-extrabold text-club-primary text-left" dir="ltr">
                      {t.name}
                    </div>
                    <div dir="ltr" className="text-[11.5px] text-club-muted mt-1 leading-snug text-left">
                      {t.description || 'Live MCP Tool'}
                    </div>
                  </div>
                  <button
                    type="button"
                    onClick={() => testTool(t.name)}
                    className="hw-btn-ghost self-start px-3 py-1.5 text-[11px] inline-flex items-center gap-1.5"
                  >
                    <Play className="w-3 h-3 text-club-primary" />
                    <span>اجرای تست زنده</span>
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
