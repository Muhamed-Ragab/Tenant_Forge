import path from "path";
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: {
      "@": path.resolve(import.meta.dirname, "./src"),
    },
  },
  build: {
    rollupOptions: {
      output: {
        manualChunks(id) {
          if (!id.includes("node_modules")) {
            return undefined;
          }
          if (
            id.includes("/react/") ||
            id.includes("\\react\\") ||
            id.includes("/react-dom/") ||
            id.includes("\\react-dom\\") ||
            id.includes("/scheduler/") ||
            id.includes("\\scheduler\\")
          ) {
            return "react-vendor";
          }
          if (id.includes("@tanstack")) {
            return "tanstack";
          }
          if (
            id.includes("recharts") ||
            id.includes("victory-vendor") ||
            id.includes("/d3-") ||
            id.includes("\\d3-")
          ) {
            return "recharts";
          }
          if (id.includes("@radix-ui") || id.includes("radix-ui")) {
            return "radix";
          }
          if (id.includes("lucide-react")) {
            return "lucide";
          }
          return undefined;
        },
      },
    },
  },
  server: {
    port: 5173,
    proxy: {
      "/api": {
        target: process.env.VITE_API_TARGET || "http://localhost:5270",
        changeOrigin: true,
      },
      "/health": {
        target: process.env.VITE_API_TARGET || "http://localhost:5270",
        changeOrigin: true,
      },
      "/openapi": {
        target: process.env.VITE_API_TARGET || "http://localhost:5270",
        changeOrigin: true,
      },
    },
  },
});
