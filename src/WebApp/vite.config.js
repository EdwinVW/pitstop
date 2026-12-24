import { defineConfig } from 'vite';
import path from 'node:path';

// Builds the front-end assets in Assets/ into wwwroot/dist/, which ASP.NET Core serves as static files:
// - main:       Bootstrap 5 (CSS + JS with Popper) and the site styles/script -> js/main.min.js, css/main.min.css
// - validation: jQuery + jquery-validation + jquery-validation-unobtrusive  -> js/validation.min.js
export default defineConfig({
  root: './Assets',
  base: '/',
  build: {
    outDir: '../wwwroot/dist',
    emptyOutDir: true,
    manifest: true,
    rollupOptions: {
      input: {
        main: path.resolve(import.meta.dirname, 'Assets/main.js'),
        validation: path.resolve(import.meta.dirname, 'Assets/validation.js')
      },
      output: {
        // Fixed file names (no hash): the views reference them directly and asp-append-version adds cache busting.
        entryFileNames: 'js/[name].min.js',
        chunkFileNames: 'js/[name]-[hash].js',
        assetFileNames: (assetInfo) => {
          const name = assetInfo.names?.[0] ?? assetInfo.name ?? '';
          if (name.endsWith('.css')) {
            return 'css/[name].min[extname]';
          }
          return 'assets/[name]-[hash][extname]';
        }
      }
    }
  },
  server: {
    port: 7005,
    strictPort: true,
    hmr: {
      protocol: 'ws',
      host: 'localhost'
    }
  }
});
