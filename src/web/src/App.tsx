import { Link, Route, Routes } from 'react-router';
import { Button } from './components/ui/button';
import { PublicLayout } from './components/layout/PublicLayout';
import { EventPage } from './features/catalog/EventPage';
import { HomePage } from './features/catalog/HomePage';

export function App() {
  return (
    <Routes>
      <Route element={<PublicLayout />}>
        <Route index element={<HomePage />} />
        <Route path="eventos/:id" element={<EventPage />} />
        <Route path="*" element={<NotFound />} />
      </Route>
    </Routes>
  );
}

function NotFound() {
  return (
    <main className="mx-auto max-w-6xl px-5 py-16 text-center">
      <h1 className="font-display-caps text-4xl">Página não encontrada</h1>
      <Button asChild className="mt-6">
        <Link to="/">Ver eventos</Link>
      </Button>
    </main>
  );
}
