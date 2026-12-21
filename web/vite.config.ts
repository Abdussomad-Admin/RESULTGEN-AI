import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// https://vite.dev/config/
export default defineConfig({
  plugins: [react()],
  server: {
    // In development the browser only talks to Vite (http://localhost:5173).
    // Vite forwards /api/* to the ASP.NET Core API (http profile in
    // src/ResultGen.Api/Properties/launchSettings.json), so the browser sees a
    // single origin and no CORS configuration is needed.
    // RESULTGEN_API_URL overrides the target, e.g. to point at an API on another port.
    proxy: {
      '/api': {
        target: process.env.RESULTGEN_API_URL ?? 'http://localhost:5033',
        changeOrigin: true,
      },
    },
  },
})
