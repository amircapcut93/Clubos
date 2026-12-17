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
          text: 'var(--club-text)',
          muted: 'var(--club-muted)',
          primary: 'var(--club-primary)',
          secondary: 'var(--club-secondary)',
          warning: 'var(--club-warning)',
          danger: 'var(--club-danger)',
        },
      },
      fontFamily: {
        sans: ['"Noto Sans Arabic"', 'Vazirmatn', 'Tahoma', 'system-ui', 'sans-serif'],
      },
    },
  },
  plugins: [],
};
