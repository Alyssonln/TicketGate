/** "Meus ingressos": filled in once Orders can be paid (issue #29). */
export function MyTicketsPage() {
  return (
    <main className="mx-auto max-w-6xl px-5 py-10">
      <h1 className="font-display-caps text-4xl">Meus ingressos</h1>
      <p className="mt-4 text-muted-foreground">
        Seus ingressos aparecem aqui assim que o pagamento é confirmado.
      </p>
    </main>
  );
}
