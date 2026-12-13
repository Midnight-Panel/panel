import type { TicketDetail, TicketStatus } from "@/api/types";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { useT } from "@/i18n";
import { SendIcon } from "@/icons";
import { cn } from "@/utils";
import { useState } from "react";

export const TICKET_MESSAGE_MAX = 8000;
export const TICKET_SUBJECT_MAX = 128;

export function TicketStatusBadge({ status }: { status: TicketStatus }) {
  const { t } = useT();
  const color = status === "Open" ? "warning" : status === "Answered" ? "success" : "gray";

  return (
    <Badge size="sm" color={color}>
      {t(`Tickets.Status.${status}`)}
    </Badge>
  );
}

/** Messages of a ticket and the reply box, used by the user page and the admin page */
export function TicketThread({ ticket, canReply, onReply }: {
  ticket: TicketDetail;
  /** False hides the reply box (closed ticket, read only staff) */
  canReply: boolean;
  onReply: (message: string) => Promise<void>;
}) {
  const { t, formatDate } = useT();
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(false);

  const send = async () => {
    if (!message.trim()) return;

    setBusy(true);
    try {
      await onReply(message.trim());
      setMessage("");
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="space-y-4">
      <ol className="space-y-3">
        {ticket.messages.map((entry) => (
          <li
            key={entry.id}
            className={cn(
              "rounded-2xl border p-4",
              entry.isStaff
                ? "border-brand-200 bg-brand-50/60 dark:border-brand-500/30 dark:bg-brand-500/5"
                : "border-gray-200 bg-white dark:border-gray-800 dark:bg-white/[0.02]",
            )}
          >
            <div className="mb-2 flex flex-wrap items-center justify-between gap-2 text-xs text-gray-500 dark:text-gray-400">
              <span className="flex items-center gap-2 font-medium text-gray-800 dark:text-white/90">
                {entry.authorName ?? t("Tickets.DeletedUser")}
                {entry.isStaff && (
                  <Badge size="sm" color="primary">
                    {t("Tickets.Staff")}
                  </Badge>
                )}
              </span>
              <span>{formatDate(entry.createdAt)}</span>
            </div>
            <p className="text-sm break-words whitespace-pre-wrap text-gray-700 dark:text-gray-300">{entry.body}</p>
          </li>
        ))}
      </ol>

      {canReply ? (
        <div className="space-y-2 rounded-2xl border border-gray-200 bg-white p-4 dark:border-gray-800 dark:bg-white/[0.02]">
          <Textarea
            rows={4}
            value={message}
            maxLength={TICKET_MESSAGE_MAX}
            placeholder={t("Tickets.ReplyPlaceholder")}
            onChange={(event) => setMessage(event.target.value)}
            onKeyDown={(event) => {
              if (event.key === "Enter" && (event.ctrlKey || event.metaKey)) void send();
            }}
          />
          <div className="flex items-center justify-between gap-2">
            <span className="text-xs text-gray-400">{t("Tickets.ReplyHint")}</span>
            <Button onClick={send} disabled={busy || !message.trim()}>
              <SendIcon />
              {t("Tickets.Send")}
            </Button>
          </div>
        </div>
      ) : (
        ticket.status === "Closed" && (
          <p className="rounded-2xl border border-dashed border-gray-200 p-4 text-center text-sm text-gray-500 dark:border-gray-800 dark:text-gray-400">
            {t("Tickets.ClosedHint")}
          </p>
        )
      )}
    </div>
  );
}
