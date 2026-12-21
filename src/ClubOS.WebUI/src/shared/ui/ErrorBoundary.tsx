import React from 'react';
import { AlertTriangle, RefreshCw } from 'lucide-react';
import { Button } from './Button';

interface Props {
  children: React.ReactNode;
  fallbackTitle?: string;
}

interface State {
  hasError: boolean;
  errorMessage: string;
}

export class ErrorBoundary extends React.Component<Props, State> {
  state: State = { hasError: false, errorMessage: '' };

  static getDerivedStateFromError(error: Error): State {
    return {
      hasError: true,
      errorMessage: error?.message || 'خطای غیرمنتظره در نمایش بخش',
    };
  }

  componentDidCatch(error: Error, info: React.ErrorInfo): void {
    console.error('[ClubOS ErrorBoundary]', error, info.componentStack);
  }

  private handleReset = () => {
    this.setState({ hasError: false, errorMessage: '' });
  };

  render() {
    if (!this.state.hasError) return this.props.children;

    return (
      <div className="club-card p-8 max-w-lg mx-auto my-10 flex flex-col items-center text-center gap-3">
        <div className="w-12 h-12 rounded-2xl bg-rose-500/15 text-rose-500 flex items-center justify-center">
          <AlertTriangle className="w-6 h-6" />
        </div>
        <h2 className="text-[16px] font-black">
          {this.props.fallbackTitle || 'خطای غیرمنتظره در نمایش این بخش'}
        </h2>
        <p className="text-[12px] text-club-muted leading-relaxed">
          برای جلوگیری از توقف سیستم پذیرش، این بخش به‌صورت ایزوله متوقف شد. می‌توانید دوباره تلاش کنید.
        </p>
        {this.state.errorMessage && (
          <code className="w-full px-3 py-2 rounded-xl bg-club-bg border border-club-border text-[11px] text-rose-500 dir-ltr text-left overflow-x-auto">
            {this.state.errorMessage}
          </code>
        )}
        <div className="flex items-center gap-2 mt-1">
          <Button
            variant="primary"
            icon={<RefreshCw className="w-4 h-4" />}
            onClick={this.handleReset}
          >
            بارگذاری مجدد بخش
          </Button>
          <Button variant="ghost" onClick={() => window.location.reload()}>
            بازنشانی کامل صفحه
          </Button>
        </div>
      </div>
    );
  }
}
