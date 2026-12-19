import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useNavigate, useSearchParams } from 'react-router';
import * as z from 'zod';
import { useLogin } from '../../api/generated/account/account';
import { LoginBody } from '../../api/generated/account/account.zod';
import { Button } from '../../components/ui/button';
import { DemoEntries } from '../demo/DemoBanner';
import { useDemo } from '../demo/demo';
import { AccountCard } from './AccountCard';
import { FormField } from './FormField';
import { safeReturnPath, useRefreshSession } from './session';

// The API's own schema (Orval), with the messages a Buyer reads.
const loginForm = LoginBody.extend({
  email: z.email('Informe um e-mail válido.'),
  password: z.string().min(1, 'Informe sua senha.'),
});

type LoginForm = z.infer<typeof loginForm>;

function refusalMessage(status: number, title: string | null | undefined): string {
  switch (status) {
    case 401:
      return 'E-mail ou senha incorretos.';
    case 423:
      return title ?? 'Sua conta está bloqueada por alguns minutos.';
    case 429:
      return 'Muitas tentativas. Aguarde um minuto e tente de novo.';
    default:
      return 'Não foi possível entrar agora. Tente de novo em instantes.';
  }
}

export function LoginPage() {
  const [searchParams] = useSearchParams();
  const returnTo = safeReturnPath(searchParams.get('voltar'));
  const navigate = useNavigate();
  const refreshSession = useRefreshSession();
  const login = useLogin();
  const [refusal, setRefusal] = useState<string | null>(null);
  const demo = useDemo();
  const form = useForm<LoginForm>({
    resolver: zodResolver(loginForm),
    defaultValues: { email: '', password: '' },
  });

  const submit = form.handleSubmit(async (values) => {
    setRefusal(null);
    const response = await login.mutateAsync({ data: values });
    if (response.status === 200) {
      await refreshSession();
      await navigate(returnTo, { replace: true });
      return;
    }
    setRefusal(refusalMessage(response.status, 'title' in response.data ? response.data.title : null));
  });

  const signUpPath = `/cadastro${returnTo === '/' ? '' : `?voltar=${encodeURIComponent(returnTo)}`}`;

  return (
    <AccountCard title="Entrar" highlight="Entrar">
      {demo && (
        <section
          aria-label="Entrar na demonstração"
          className="mt-6 rounded-card border-2 border-dashed border-border p-4"
        >
          <p className="text-sm font-semibold">Só quer conhecer? Entre com um clique, sem cadastro:</p>
          <div className="mt-3">
            <DemoEntries />
          </div>
        </section>
      )}
      <form noValidate onSubmit={(event) => void submit(event)} className="mt-6 space-y-4">
        {refusal && (
          <p
            role="alert"
            className="rounded-button border-2 border-destructive bg-card p-3 text-sm font-semibold"
          >
            {refusal}
          </p>
        )}
        <FormField
          id="email"
          label="E-mail"
          type="email"
          autoComplete="email"
          error={form.formState.errors.email?.message}
          {...form.register('email')}
        />
        <FormField
          id="password"
          label="Senha"
          type="password"
          autoComplete="current-password"
          error={form.formState.errors.password?.message}
          {...form.register('password')}
        />
        <Button type="submit" size="lg" className="w-full" disabled={form.formState.isSubmitting}>
          Entrar
        </Button>
      </form>
      <p className="mt-6 text-sm">
        Ainda não tem conta?{' '}
        <Link to={signUpPath} className="font-semibold underline">
          Criar conta
        </Link>
      </p>
    </AccountCard>
  );
}
