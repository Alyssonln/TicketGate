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
