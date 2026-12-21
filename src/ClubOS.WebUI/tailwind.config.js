/** @type {import('tailwindcss').Config} */
export default {
  content: ['./index.html', './src/**/*.{ts,tsx}'],
  theme: {
    extend: {
      colors: {
        club: {
          bg: 'var(--club-bg)',
          surface: 'var(--club-surface)',
          surface2: 'var(--club-surface-2)',
          border: 'var(--club-border)',
          borderStrong: 'var(--club-border-strong)',
          text: 'var(--club-text)',
          muted: 'var(--club-muted)',
          primary: 'var(--club-primary)',
          secondary: 'var(--club-secondary)',
          ok: 'var(--club-ok)',
          warning: 'var(--club-warning)',
          danger: 'var(--club-danger)',
          purple: 'var(--club-purple)',
        },
      },
      fontFamily: {
        sans: ['"Noto Sans Arabic"', 'Vazirmatn', 'Tahoma', 'system-ui', 'sans-serif'],
      },
    },
  },
  plugins: [],
};
