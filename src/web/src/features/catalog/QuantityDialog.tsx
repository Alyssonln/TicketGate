import { Dialog, DialogContent, DialogDescription, DialogTitle } from '../../components/ui/dialog';
import { cn } from '../../lib/cn';

/** "Quantos ingressos?": the Buyer picks the group size first, from 1 up to the Event's limit per person. */
export function QuantityDialog({
  open,
  onOpenChange,
  limit,
  selected,
  onSelect,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  limit: number;
  selected: number | null;
  onSelect: (quantity: number) => void;
}) {
  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent>
        <DialogTitle>Quantos ingressos?</DialogTitle>
        <DialogDescription>Mostraremos só as opções disponíveis para essa quantidade.</DialogDescription>
        <div className="mt-5 grid grid-cols-6 gap-2">
          {Array.from({ length: limit }, (_, index) => index + 1).map((quantity) => (
            <button
              key={quantity}
              type="button"
              onClick={() => {
                onSelect(quantity);
              }}
              className={cn(
                'h-12 rounded-button border-2 border-border font-bold',
                quantity === selected ? 'bg-primary text-primary-foreground' : 'bg-card hover:bg-accent-soft',
              )}
            >
              {quantity}
            </button>
          ))}
        </div>
      </DialogContent>
    </Dialog>
  );
}
