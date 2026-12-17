/// <reference types="vitest/config" />
import tailwindcss from '@tailwindcss/vite';
import react from '@vitejs/plugin-react';
import { defineConfig } from 'vite';

// Aspire injects the API's address as API_HTTPS / API_HTTP (resource "api" in the AppHost).
const apiTarget = process.env.API_HTTPS ?? process.env.API_HTTP;

export default defineConfig({
  plugins: [react(), tailwindcss()],
  server: {
    // Same origin in dev too (ADR 0003): the browser only talks to Vite, which forwards /api.
    // ws: the SignalR hub (/api/hubs/orders) upgrades to a WebSocket through the same proxy.
    proxy: apiTarget
      ? { '/api': { target: apiTarget, changeOrigin: true, secure: false, ws: true } }
      : undefined,
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    restoreMocks: true,
  },
});
