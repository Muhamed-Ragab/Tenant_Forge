import { useState } from "react";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Textarea } from "@/components/ui/textarea";

interface ConfirmReasonDialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description: string;
  confirmLabel: string;
  variant?: "default" | "destructive" | "accent";
  requireReason?: boolean;
  isSubmitting?: boolean;
  onConfirm: (reason: string) => void | Promise<void>;
}

export function ConfirmReasonDialog({
  open,
  onOpenChange,
  title,
  description,
  confirmLabel,
  variant = "destructive",
  requireReason = true,
  isSubmitting = false,
  onConfirm,
}: ConfirmReasonDialogProps) {
  const [reason, setReason] = useState("");

  const canSubmit = !isSubmitting && (!requireReason || reason.trim().length > 0);

  const handleConfirm = async () => {
    if (!canSubmit) return;
    await onConfirm(reason.trim());
    setReason("");
    onOpenChange(false);
  };

  return (
    <AlertDialog open={open} onOpenChange={onOpenChange}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>{title}</AlertDialogTitle>
          <AlertDialogDescription>{description}</AlertDialogDescription>
        </AlertDialogHeader>

        {requireReason && (
          <div className="space-y-1.5">
            <label
              htmlFor="operator-reason"
              className="block text-xs font-medium text-foreground"
            >
              Operator Reason (recorded in audit log)
            </label>
            <Textarea
              id="operator-reason"
              placeholder="Enter concise operational justification..."
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              rows={3}
            />
          </div>
        )}

        <AlertDialogFooter>
          <AlertDialogCancel onClick={() => setReason("")}>Cancel</AlertDialogCancel>
          <AlertDialogAction
            variant={variant === "destructive" ? "destructive" : "default"}
            className={
              variant === "accent"
                ? "bg-accent text-accent-foreground hover:bg-accent/90"
                : undefined
            }
            disabled={!canSubmit}
            onClick={(e) => {
              e.preventDefault();
              void handleConfirm();
            }}
          >
            {isSubmitting ? "Submitting..." : confirmLabel}
          </AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}
