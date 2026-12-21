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
    proxy: {
      '/api': {
        target: 'http://localhost:5033',
        changeOrigin: true,
      },
    },
  },
})
