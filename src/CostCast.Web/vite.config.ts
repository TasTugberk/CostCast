import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// The production build goes into the API's wwwroot so IIS serves one site.
export default defineConfig({
  plugins: [react()],
  build: {
    outDir: '../CostCast.Api/wwwroot',
    emptyOutDir: true
  },
  server: {
    port: 5173,
    proxy: { '/api': 'http://localhost:5050' }
  }
});
