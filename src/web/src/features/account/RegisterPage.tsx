import { zodResolver } from '@hookform/resolvers/zod';
import { useState } from 'react';
import { useForm } from 'react-hook-form';
import { Link, useNavigate, useSearchParams } from 'react-router';
import * as z from 'zod';
import { useRegister } from '../../api/generated/account/account';
import {
  RegisterBody,
  registerBodyEmailMax,
  registerBodyNameMax,
  registerBodyPasswordMax,
  registerBodyPasswordMin,
} from '../../api/generated/account/account.zod';
import { Button } from '../../components/ui/button';
import { AccountCard } from './AccountCard';
import { FormField } from './FormField';
import { safeReturnPath, useRefreshSession } from './session';

const passwordMessage = `A senha precisa ter pelo menos ${String(registerBodyPasswordMin)} caracteres.`;

// The API's own schema and limits (Orval), with the messages a Buyer reads.
const registerForm = RegisterBody.extend({
  name: z.string().trim().min(1, 'Informe seu nome.').max(registerBodyNameMax, 'Nome muito longo.'),
  email: z.email('Informe um e-mail válido.').max(registerBodyEmailMax, 'E-mail muito longo.'),
  password: z
    .string()
    .min(registerBodyPasswordMin, passwordMessage)
    .max(registerBodyPasswordMax, 'Senha muito longa.'),
});

type RegisterForm = z.infer<typeof registerForm>;
type Field = keyof RegisterForm;

const apiFields: Record<string, Field> = { Name: 'name', Email: 'email', Password: 'password' };

export function RegisterPage() {
  const [searchParams] = useSearchParams();
  const returnTo = safeReturnPath(searchParams.get('voltar'));
  const navigate = useNavigate();
  const refreshSession = useRefreshSession();
  const register = useRegister();
  const [refusal, setRefusal] = useState<{ message: string; emailTaken: boolean } | null>(null);
  const form = useForm<RegisterForm>({
    resolver: zodResolver(registerForm),
    defaultValues: { name: '', email: '', password: '' },
  });

  const submit = form.handleSubmit(async (values) => {
    setRefusal(null);
    const response = await register.mutateAsync({ data: values });
    if (response.status === 201) {
      await refreshSession();
      await navigate(returnTo, { replace: true });
      return;
    }

    if (response.status === 400 && 'errors' in response.data && response.data.errors) {
      for (const [apiField, messages] of Object.entries(response.data.errors)) {
        const field = apiFields[apiField] as Field | undefined;
        if (field) {
          form.setError(field, { message: messages[0] });
        }
      }
      return;
    }

    setRefusal(
      response.status === 409
        ? { message: 'Já existe uma conta com este e-mail.', emailTaken: true }
        : response.status === 429
          ? { message: 'Muitas tentativas. Aguarde um minuto e tente de novo.', emailTaken: false }
          : {
              message: 'Não foi possível criar a conta agora. Tente de novo em instantes.',
              emailTaken: false,
            },
    );
  });

  return (
    <AccountCard title="Criar conta" highlight="conta">
      <form noValidate onSubmit={(event) => void submit(event)} className="mt-6 space-y-4">
        {refusal && (
          <p
            role="alert"
            className="rounded-button border-2 border-destructive bg-card p-3 text-sm font-semibold"
          >
            {refusal.message}{' '}
            {refusal.emailTaken && (
              <Link to="/entrar" className="underline">
                Entrar
              </Link>
            )}
          </p>
        )}
        <FormField
          id="name"
          label="Nome"
          autoComplete="name"
          error={form.formState.errors.name?.message}
          {...form.register('name')}
        />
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
          autoComplete="new-password"
          error={form.formState.errors.password?.message}
          {...form.register('password')}
        />
        <Button type="submit" size="lg" className="w-full" disabled={form.formState.isSubmitting}>
          Criar conta
        </Button>
      </form>
    </AccountCard>
  );
}
