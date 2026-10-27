import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    port: 5173, strictPort: true,
    // Set an explicit hostname for your HTTPS tunnel. Never allow arbitrary hosts.
    allowedHosts: process.env.DEV_TUNNEL_HOST ? [process.env.DEV_TUNNEL_HOST] : [],
    proxy: { '/api': { target: process.env.API_PROXY_TARGET ?? 'http://localhost:5106', changeOrigin: false } },
  },
});
