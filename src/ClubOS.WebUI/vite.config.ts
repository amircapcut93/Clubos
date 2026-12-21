import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import { fileURLToPath, URL } from 'node:url';

export default defineConfig({
  plugins: [react()],
  base: './',
  resolve: {
    alias: {
      '@': fileURLToPath(new URL('./src', import.meta.url)),
      '@shared': fileURLToPath(new URL('./src/shared', import.meta.url)),
      '@features': fileURLToPath(new URL('./src/features', import.meta.url)),
      '@layout': fileURLToPath(new URL('./src/layout', import.meta.url)),
    },
  },
  build: {
    outDir: '../ClubOS.Desktop/wwwroot-react',
    emptyOutDir: true,
  },
});
