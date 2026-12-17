import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

export default defineConfig({
  plugins: [react()],
  base: './',
  clearScreen: false,
  server: {
    port: 1420,
    strictPort: true,
    proxy: {
      '/api': 'http://127.0.0.1:43880',
      '/mcp': 'http://127.0.0.1:43880',
    },
  },
  build: {
    outDir: 'dist',
    target: ['es2021', 'chrome105'],
  },
});
