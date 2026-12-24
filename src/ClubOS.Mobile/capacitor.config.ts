import type { CapacitorConfig } from '@capacitor/cli';

const config: CapacitorConfig = {
  appId: 'ir.alphafitness.clubos',
  appName: 'ClubOS Alpha',
  webDir: 'dist',
  server: {
    androidScheme: 'http',
    cleartext: true,
  },
  android: {
    allowMixedContent: true,
    backgroundColor: '#16181d',
  },
  plugins: {
    StatusBar: {
      overlaysWebView: false,
      backgroundColor: '#1b1e24',
      style: 'DARK',
    },
  },
};

export default config;
