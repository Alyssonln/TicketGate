import { vi } from 'vitest';

/**
 * Vitest 5 cannot send a jsdom FormData holding a jsdom File through fetch ("cannot read the bytes of a jsdom
 * Blob"). Tests that upload a file swap in Node's own FormData and File, which fetch sends as multipart like a
 * browser would. jsdom replaces both globals, but not Response, whose parsed forms are Node's.
 * Returns a factory of Files to give to `userEvent.upload`.
 */
export async function nativeUploads() {
  const parsed = await new Response('', {
    headers: { 'content-type': 'application/x-www-form-urlencoded' },
  }).formData();
  vi.stubGlobal('FormData', parsed.constructor);

  // The app's tsconfig has no Node types; tests run in Node, where this module exists.
  const nodeBuffer = 'node:buffer';
  const buffer = (await import(/* @vite-ignore */ nodeBuffer)) as { File: typeof File };
  return (bytes: Uint8Array<ArrayBuffer>, name: string, type: string) =>
    new buffer.File([bytes], name, { type });
}
