import { defineConfig } from 'vite';
import { configDefaults } from 'vitest/config';
import solid from 'vite-plugin-solid';

export default defineConfig({
  plugins: [solid()],
  build: { target: 'esnext' },
  test: { environment: 'node', exclude: [...configDefaults.exclude, 'e2e/**'] },
});
