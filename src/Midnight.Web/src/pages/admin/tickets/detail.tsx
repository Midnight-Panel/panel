import { adminTicketsApi } from "@/api/extension-features";
import type { TicketDetail } from "@/api/types";
import { useAuth } from "@/auth/AuthContext";
import { FeatureGate } from "@/components/shared/feature-gate";
import { PageLoader, RequirePermission } from "@/components/shared/guards";
import { PageHeader } from "@/components/shared/page-header";
import { Button } from "@/components/ui/button";
import { useT } from "@/i18n";
import { TicketIcon, TrashBinIcon } from "@/icons";
import { useConfirm } from "@/lib/confirm";
import { notifyError, notifySuccess } from "@/lib/notify";
import { Permissions } from "@/lib/permissions";
import { TicketStatusBadge, TicketThread } from "@/pages/support/components";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate, useParams } from "react-router";

function AdminTicket() {
  const { t, formatDate } = useT();
  const { can } = useAuth();
  const confirm = useConfirm();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const id = Number(useParams().id);
  const queryKey = ["admin", "tickets", "detail", id];
  const canWrite = can(Permissions.AdminTicketsWrite);

  const { data: ticket, error } = useQuery({ queryKey, queryFn: () => adminTicketsApi.get(id), enabled: Number.isFinite(id) });

  const update = async (next: TicketDetail) => {
    queryClient.setQueryData(queryKey, next);
    await queryClient.invalidateQueries({ queryKey: ["admin", "tickets"], exact: false });
  };

  const reply = async (message: string) => {
    try {
      await update(await adminTicketsApi.reply(id, message));
    } catch (err) {
      notifyError(err);
      throw err;
    }
  };

  const toggleClosed = async () => {
    if (!ticket) return;

    try {
      await update(await adminTicketsApi.setStatus(id, ticket.status === "Closed" ? "Open" : "Closed"));
      notifySuccess(t("Common.Saved"));
    } catch (err) {
      notifyError(err);
    }
  };

  const remove = async () => {
    if (!ticket) return;

    const confirmed = await confirm({
      title: t("Tickets.Delete"),
      message: t("Tickets.DeleteConfirm", ticket.subject),
      confirmLabel: t("Common.Delete"),
      cancelLabel: t("Common.Cancel"),
    });
    if (!confirmed) return;

    try {
      await adminTicketsApi.delete(id);
      queryClient.removeQueries({ queryKey });
      await queryClient.invalidateQueries({ queryKey: ["admin", "tickets"] });
      notifySuccess(t("Tickets.Deleted"));
      navigate("/admin/tickets");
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
        crumbs={[{ label: t("Nav.Admin.Tickets"), to: "/admin/tickets" }]}
        description={
          <span className="flex flex-wrap items-center gap-2">
            <TicketStatusBadge status={ticket.status} />
            <span>
              #{ticket.id} · {ticket.username} · {t("Tickets.OpenedAt", formatDate(ticket.createdAt))}
            </span>
          </span>
        }
        actions={canWrite && (
          <>
            <Button variant="outline" onClick={toggleClosed}>
              {ticket.status === "Closed" ? t("Tickets.Reopen") : t("Tickets.Close")}
            </Button>
            <Button variant="destructive" onClick={remove}>
              <TrashBinIcon />
              {t("Common.Delete")}
            </Button>
          </>
        )}
      />

      <TicketThread ticket={ticket} canReply={canWrite && ticket.status !== "Closed"} onReply={reply} />
    </>
  );
}

export default function AdminTicketPage() {
  return (
    <RequirePermission permission={Permissions.AdminTicketsRead}>
      <FeatureGate feature="tickets">
        <AdminTicket />
      </FeatureGate>
    </RequirePermission>
  );
}
