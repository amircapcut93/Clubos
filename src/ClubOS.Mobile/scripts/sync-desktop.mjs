import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const srcDir = path.resolve(__dirname, '..', 'dist');
const dstDir = path.resolve(__dirname, '..', '..', 'ClubOS.Desktop', 'wwwroot-mobile');

if (!fs.existsSync(srcDir)) {
  console.error('[sync-desktop] dist directory not found:', srcDir);
  process.exit(1);
}

fs.rmSync(dstDir, { recursive: true, force: true });
fs.mkdirSync(dstDir, { recursive: true });
fs.cpSync(srcDir, dstDir, { recursive: true });
console.log('[sync-desktop] Synced', srcDir, '->', dstDir);
