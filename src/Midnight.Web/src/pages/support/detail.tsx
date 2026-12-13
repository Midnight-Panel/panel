import { ticketsApi } from "@/api/extension-features";
import type { TicketDetail } from "@/api/types";
import { FeatureGate } from "@/components/shared/feature-gate";
import { PageLoader } from "@/components/shared/guards";
import { PageHeader } from "@/components/shared/page-header";
import { Button } from "@/components/ui/button";
import { useT } from "@/i18n";
import { TicketIcon } from "@/icons";
import { useConfirm } from "@/lib/confirm";
import { notifyError, notifySuccess } from "@/lib/notify";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useParams } from "react-router";
import { TicketStatusBadge, TicketThread } from "./components";

function SupportTicket() {
  const { t, formatDate } = useT();
  const confirm = useConfirm();
  const queryClient = useQueryClient();
  const id = Number(useParams().id);
  const queryKey = ["tickets", "detail", id];

  const { data: ticket, error } = useQuery({ queryKey, queryFn: () => ticketsApi.get(id), enabled: Number.isFinite(id) });

  const update = async (next: TicketDetail) => {
    queryClient.setQueryData(queryKey, next);
    await queryClient.invalidateQueries({ queryKey: ["tickets", "mine"] });
  };

  const reply = async (message: string) => {
    try {
      await update(await ticketsApi.reply(id, message));
    } catch (err) {
      notifyError(err);
      throw err;
    }
  };

  const close = async () => {
    const confirmed = await confirm({
      title: t("Tickets.Close"),
      message: t("Tickets.CloseConfirm"),
      confirmLabel: t("Tickets.Close"),
      cancelLabel: t("Common.Cancel"),
      danger: false,
    });
    if (!confirmed) return;

    try {
      await update(await ticketsApi.close(id));
      notifySuccess(t("Tickets.ClosedToast"));
    } catch (err) {
      notifyError(err);
    }
  };

  if (error) return <p className="text-sm text-red-500">{error.message}</p>;
  if (!ticket) return <PageLoader />;

  return (
    <>
      <PageHeader
        icon={<TicketIcon />}
        title={ticket.subject}
        crumbs={[{ label: t("Tickets.SupportTitle"), to: "/support" }]}
        description={
          <span className="flex flex-wrap items-center gap-2">
            <TicketStatusBadge status={ticket.status} />
            <span>#{ticket.id} · {t("Tickets.OpenedAt", formatDate(ticket.createdAt))}</span>
          </span>
        }
        actions={ticket.status !== "Closed" && (
          <Button variant="outline" onClick={close}>{t("Tickets.Close")}</Button>
        )}
      />

      <TicketThread ticket={ticket} canReply={ticket.status !== "Closed"} onReply={reply} />
    </>
  );
}

export default function SupportTicketPage() {
  return (
    <FeatureGate feature="tickets">
      <SupportTicket />
    </FeatureGate>
  );
}
