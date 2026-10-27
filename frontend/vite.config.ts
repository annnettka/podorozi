import { defineConfig, loadEnv } from 'vite';
import react from '@vitejs/plugin-react';
import tailwindcss from '@tailwindcss/vite';

export const developmentTunnelSuffixes = ['.trycloudflare.com', '.ngrok-free.app', '.ngrok-free.dev', '.ngrok.app', '.ngrok.io'];
export function forwardedProtocol(host: string | undefined, forwarded: string | string[] | undefined, encrypted = false) {
  // Cloudflare overwrites X-Forwarded-Proto. Accept it only for a Quick Tunnel host;
  // ordinary localhost HTTP requests cannot upgrade themselves with a forged header.
  const hostname = host?.toLowerCase().replace(/:\d+$/, '');
  const tunnelHost = hostname && developmentTunnelSuffixes.some(suffix => hostname.endsWith(suffix));
  return encrypted || (tunnelHost && forwarded === 'https') ? 'https' : 'http';
}

export default defineConfig(({ command, mode, isPreview }) => {
  const env = loadEnv(mode, process.cwd(), ['API_PROXY_TARGET', 'DEV_TUNNEL_HOST']);
  const development = command === 'serve' && mode === 'development' && !isPreview;
  return {
    // The release script supplies only reviewed public values, ignoring local dotenv files.
    envDir: command === 'build' && process.env.PODOROZI_PRODUCTION_BUILD === '1' ? false : undefined,
    plugins: [react(), tailwindcss()],
    server: {
      host: '127.0.0.1', port: 5173, strictPort: true,
      // A scoped suffix, never `true`. Production/preview do not allow Quick Tunnel hosts.
      allowedHosts: development ? [...developmentTunnelSuffixes, ...(env.DEV_TUNNEL_HOST ? [env.DEV_TUNNEL_HOST] : [])] : [],
      proxy: {
        '/api': {
          target: env.API_PROXY_TARGET || 'http://localhost:5000',
          // Preserve the public Host so the API's same-origin CSRF check sees the tunnel origin.
          changeOrigin: false,
          configure(proxy) {
            proxy.on('proxyReq', (outgoing, incoming) => {
              const encrypted = 'encrypted' in incoming.socket && incoming.socket.encrypted === true;
              outgoing.setHeader('X-Forwarded-Proto', forwardedProtocol(incoming.headers.host, incoming.headers['x-forwarded-proto'], encrypted));
              outgoing.removeHeader('X-Forwarded-Host');
            });
          },
        },
      },
    },
  };
});
