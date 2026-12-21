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
          recessed: 'var(--club-recessed)',
          border: 'var(--club-border)',
          borderStrong: 'var(--club-border-strong)',
          text: 'var(--club-text)',
          muted: 'var(--club-muted)',
          primary: 'rgb(var(--club-primary-rgb) / <alpha-value>)',
          primary2: 'var(--club-primary-2)',
          primaryInk: 'var(--club-primary-ink)',
          secondary: 'rgb(var(--club-secondary-rgb) / <alpha-value>)',
          ok: 'var(--club-ok)',
          warning: 'var(--club-warning)',
          danger: 'var(--club-danger)',
          info: 'var(--club-info)',
        },
      },
      fontFamily: {
        sans: ['Vazirmatn', 'Tahoma', 'system-ui', 'sans-serif'],
        mono: ['ui-monospace', 'SFMono-Regular', 'Consolas', 'monospace'],
      },
    },
  },
  plugins: [],
};
