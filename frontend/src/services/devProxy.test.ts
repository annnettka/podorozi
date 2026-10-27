import { afterEach, describe, expect, it, vi } from 'vitest';
import viteConfig, { forwardedProtocol } from '../../vite.config';

afterEach(() => vi.unstubAllEnvs());
describe('local Quick Tunnel configuration', () => {
  it('proxies /api to port 5000 while preserving the external host', () => {
    vi.stubEnv('API_PROXY_TARGET', '');
    const config = viteConfig({ command: 'serve', mode: 'development' });
    const proxy = config.server?.proxy?.['/api'];
    expect(proxy).toMatchObject({ target: 'http://localhost:5000', changeOrigin: false });
    expect(config.server?.host).toBe('127.0.0.1');
    expect(config.server?.allowedHosts).toContain('.trycloudflare.com');
    expect(config.server?.allowedHosts).not.toBe(true);
  });
  it('does not allow tunnel hosts in production or preview configuration', () => {
    expect(viteConfig({ command: 'build', mode: 'production' }).server?.allowedHosts).toEqual([]);
    expect(viteConfig({ command: 'serve', mode: 'production', isPreview: true }).server?.allowedHosts).toEqual([]);
  });
  it('forwards Cloudflare HTTPS without trusting arbitrary hosts or protocol chains', () => {
    expect(forwardedProtocol('calm-route.trycloudflare.com', 'https')).toBe('https');
    expect(forwardedProtocol('podorozi.ngrok-free.app', 'https')).toBe('https');
    expect(forwardedProtocol('podorozi.ngrok-free.dev', 'https')).toBe('https');
    expect(forwardedProtocol('podorozi.ngrok-free.app.attacker.example', 'https')).toBe('http');
    expect(forwardedProtocol('127.0.0.1:5173', 'https')).toBe('http');
    expect(forwardedProtocol('trycloudflare.com.attacker.example', 'https')).toBe('http');
    expect(forwardedProtocol('calm-route.trycloudflare.com', 'https,http')).toBe('http');
    expect(forwardedProtocol('calm-route.trycloudflare.com', undefined)).toBe('http');
    expect(forwardedProtocol('localhost:5173', undefined, true)).toBe('https');
  });
});
