import { defineConfig, mergeConfig } from 'vite';
import upstream from './vite.config';

// Keep the pinned Vite/React configuration. Only add runner-local, same-origin
// routing and the bootstrap configuration normally provided by Django's SPA view.
export default defineConfig(async (env) => mergeConfig(await upstream(env), {
  plugins: [{
    name: 'p0-spike-bootstrap',
    transformIndexHtml() {
      return [{
        tag: 'script',
        injectTo: 'head-prepend',
        children: "window.INVENTREE_SETTINGS={server_list:{'p0':{host:location.origin,name:'P0 spike'}},default_server:'p0',show_server_selector:false,api_host:location.origin,base_url:'web'};"
      }];
    }
  }],
  server: {
    // Vite 7.3.7 runs its CORS middleware before the proxy; the default
    // middleware ends OPTIONS with 204, including application metadata.
    // This loopback spike is same-origin. Forward OPTIONS to Kestrel,
    // without enabling any cross-origin access or weakening backend CSRF.
    cors: false,
    proxy: {
      '/api': { target: 'http://127.0.0.1:8000', changeOrigin: false },
      '/auth': { target: 'http://127.0.0.1:8000', changeOrigin: false },
      '/static': { target: 'http://127.0.0.1:8000', changeOrigin: false },
      '/media': { target: 'http://127.0.0.1:8000', changeOrigin: false }
    }
  }
}));
