import { defineConfig } from 'orval';

// The OpenAPI document is written by `dotnet build` of TicketGate.Api (see its csproj).
const input = './openapi/ticketgate-api.json';

export default defineConfig({
  api: {
    input,
    output: {
      mode: 'tags-split',
      target: './src/api/generated',
      schemas: './src/api/generated/model',
      client: 'react-query',
      httpClient: 'fetch',
      mock: true,
      clean: true,
      override: {
        // Adds the antiforgery header to mutations and reports expired sessions (src/api/apiFetch.ts).
        mutator: { path: './src/api/apiFetch.ts', name: 'apiFetch' },
      },
    },
  },
  apiZod: {
    input,
    output: {
      mode: 'tags-split',
      target: './src/api/generated',
      fileExtension: '.zod.ts',
      client: 'zod',
    },
  },
});
