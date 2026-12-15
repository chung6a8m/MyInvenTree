import { defineConfig, mergeConfig } from 'vite';
import upstream from './vite.config';

// Applied to the verified, otherwise unchanged upstream source at build time.
// Kestrel serves /web and all API requests from one HTTPS origin. No CORS proxy,
// forwarding-header trust, or browser interception is needed.
export default defineConfig(async (env) => mergeConfig(await upstream(env), {
  base: '/web/',
  build: {
    outDir: 'dist',
    sourcemap: false
  },
  plugins: [{
    name: 'myinventree-same-origin-bootstrap',
    transformIndexHtml() {
      return [{
        tag: 'script',
        injectTo: 'head-prepend',
        children: "window.INVENTREE_SETTINGS={server_list:{'myinventree':{host:location.origin,name:'MyInvenTree'}},default_server:'myinventree',show_server_selector:false,api_host:location.origin,base_url:'web'};"
      }];
    }
  }]
}));
