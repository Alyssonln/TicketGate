import { useState } from 'react';
import { Button } from '../../components/ui/button';
import {
  Dialog,
  DialogClose,
  DialogContent,
  DialogDescription,
  DialogTitle,
} from '../../components/ui/dialog';
import { adminButton } from './adminStyles';

interface DecisionDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description: string;
  confirmLabel: string;
  /** Asks for a required reason under this label; without it, the dialog only confirms. */
  reasonLabel?: string;
  pending: boolean;
  /** What went wrong deciding, shown in the dialog. */
  failure: string | null;
  onConfirm: (reason: string) => void;
}

/** Confirms an Administrator's decision on a cancellation, with the reason it needs when it needs one. */
export function DecisionDialog({
  open,
  onOpenChange,
  title,
  description,
  confirmLabel,
  reasonLabel,
  pending,
  failure,
  onConfirm,
}: DecisionDialogProps) {
  const [reason, setReason] = useState('');
  const [missing, setMissing] = useState(false);
  const error = missing ? 'Informe o motivo.' : failure;

  return (
    <Dialog
      open={open}
      onOpenChange={(next) => {
        setMissing(false);
        onOpenChange(next);
      }}
    >
      <DialogContent className="admin-theme">
        <DialogTitle>{title}</DialogTitle>
        <DialogDescription>{description}</DialogDescription>
        {reasonLabel && (
          <label className="mt-4 grid gap-1 text-sm font-medium">
            {reasonLabel}
            <textarea
              className="min-h-20 rounded-button border border-input bg-background p-2 font-normal"
              maxLength={500}
              value={reason}
              onChange={(event) => {
                setReason(event.target.value);
              }}
            />
          </label>
        )}
        {error && (
          <p role="alert" className="mt-3 text-sm font-medium text-destructive">
            {error}
          </p>
        )}
        <div className="mt-6 flex justify-end gap-2">
          <DialogClose asChild>
            <Button variant="ghost" size="sm" className={adminButton}>
              Voltar
            </Button>
          </DialogClose>
          <Button
            size="sm"
            className={adminButton}
            disabled={pending}
            onClick={() => {
              if (reasonLabel && reason.trim() === '') {
                setMissing(true);
                return;
              }
              setMissing(false);
              onConfirm(reason.trim());
            }}
          >
            {confirmLabel}
          </Button>
        </div>
      </DialogContent>
    </Dialog>
  );
}
