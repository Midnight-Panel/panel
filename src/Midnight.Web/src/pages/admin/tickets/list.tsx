import { adminTicketsApi } from "@/api/extension-features";
import type { TicketStatus, TicketSummary } from "@/api/types";
import { DataTable, type DataTableColumn } from "@/components/shared/data-table";
import { FeatureGate } from "@/components/shared/feature-gate";
import { RequirePermission } from "@/components/shared/guards";
import { useT } from "@/i18n";
import { Permissions } from "@/lib/permissions";
import { TicketStatusBadge } from "@/pages/support/components";
import { cn } from "@/utils";
import { useState } from "react";
import { Link } from "react-router";

const filters: Array<TicketStatus | undefined> = [undefined, "Open", "Answered", "Closed"];

function AdminTickets() {
  const { t, formatDate } = useT();
  const [status, setStatus] = useState<TicketStatus | undefined>("Open");

  const columns: DataTableColumn<TicketSummary>[] = [
    { key: "id", title: "ID", render: (ticket) => <span className="text-gray-400">#{ticket.id}</span> },
    {
      key: "subject", title: t("Tickets.Subject"), sortKey: "subject",
      render: (ticket) => (
        <Link to={`/admin/tickets/${ticket.id}`} className="font-medium text-gray-800 hover:text-brand-500 dark:text-white/90">
          {ticket.subject}
        </Link>
      ),
    },
    { key: "user", title: t("Common.User"), render: (ticket) => ticket.username },
    { key: "status", title: t("Common.Status"), render: (ticket) => <TicketStatusBadge status={ticket.status} /> },
    { key: "messages", title: t("Tickets.Messages"), render: (ticket) => ticket.messageCount },
    { key: "created", title: t("Tickets.CreatedAt"), sortKey: "createdAt", render: (ticket) => formatDate(ticket.createdAt) },
    { key: "updated", title: t("Tickets.LastActivity"), sortKey: "updatedAt", render: (ticket) => formatDate(ticket.updatedAt) },
  ];

  return (
    <DataTable
      queryKey={["admin", "tickets", status ?? "all"]}
      load={(query) => adminTicketsApi.list(query, status)}
      columns={columns}
      rowKey={(ticket) => ticket.id}
      title={t("Nav.Admin.Tickets")}
      description={t("Tickets.AdminDescription")}
      toolbar={
        <div className="flex items-center rounded-lg border border-gray-200 p-0.5 text-xs dark:border-gray-800">
          {filters.map((filter) => (
            <button
              key={filter ?? "all"}
              type="button"
              onClick={() => setStatus(filter)}
              className={cn(
                "rounded-md px-2.5 py-1 font-medium transition-colors",
                status === filter
                  ? "bg-brand-500 text-white"
                  : "text-gray-500 hover:text-gray-800 dark:text-gray-400 dark:hover:text-white",
              )}
            >
              {filter ? t(`Tickets.Status.${filter}`) : t("Tickets.All")}
            </button>
          ))}
        </div>
      }
    />
  );
}

export default function AdminTicketsPage() {
  return (
    <RequirePermission permission={Permissions.AdminTicketsRead}>
      <FeatureGate feature="tickets">
        <AdminTickets />
      </FeatureGate>
    </RequirePermission>
  );
}
