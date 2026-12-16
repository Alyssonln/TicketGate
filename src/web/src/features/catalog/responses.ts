/**
 * Orval's fetch client resolves with any status. The catalog only shows a 200's body; anything else
 * (a 400, or a proxy's empty 502 while the API restarts) becomes a query error.
 */
export function okBody<Response extends { status: number; data: unknown }>(
  response: Response,
): Extract<Response, { status: 200 }>['data'] {
  if (response.status !== 200) {
    throw new Error(`Unexpected status ${String(response.status)}`);
  }
  return response.data;
}
