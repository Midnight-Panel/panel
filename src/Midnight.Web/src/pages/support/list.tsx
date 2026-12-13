import { extensionFeaturesQueryKey, ticketsApi, useExtensionFeatures } from "@/api/extension-features";
import type { TicketSummary } from "@/api/types";
import { DataTable, type DataTableColumn } from "@/components/shared/data-table";
import { FeatureGate } from "@/components/shared/feature-gate";
import { PageHeader } from "@/components/shared/page-header";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Field, FieldError, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { useT } from "@/i18n";
import { PlusIcon, TicketIcon } from "@/icons";
import { notifyError, notifySuccess } from "@/lib/notify";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate } from "react-router";
import { TICKET_MESSAGE_MAX, TICKET_SUBJECT_MAX, TicketStatusBadge } from "./components";

interface CreateForm {
  subject: string;
  message: string;
}

function SupportTickets() {
  const { t, formatDate } = useT();
  const { features } = useExtensionFeatures();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const { register, handleSubmit, reset, formState: { errors, isSubmitting } } = useForm<CreateForm>({ mode: "onTouched" });

  const columns: DataTableColumn<TicketSummary>[] = [
    { key: "id", title: "ID", render: (ticket) => <span className="text-gray-400">#{ticket.id}</span> },
    {
      key: "subject", title: t("Tickets.Subject"), sortKey: "subject",
      render: (ticket) => (
        <Link to={`/support/${ticket.id}`} className="font-medium text-gray-800 hover:text-brand-500 dark:text-white/90">
          {ticket.subject}
        </Link>
      ),
    },
    { key: "status", title: t("Common.Status"), render: (ticket) => <TicketStatusBadge status={ticket.status} /> },
    { key: "messages", title: t("Tickets.Messages"), render: (ticket) => ticket.messageCount },
    { key: "updated", title: t("Tickets.LastActivity"), sortKey: "updatedAt", render: (ticket) => formatDate(ticket.updatedAt) },
  ];

  const create = async (values: CreateForm) => {
    try {
      const ticket = await ticketsApi.create(values);
      await queryClient.invalidateQueries({ queryKey: ["tickets"] });
      setOpen(false);
      notifySuccess(t("Tickets.Created"));
      navigate(`/support/${ticket.id}`);
    } catch (error) {
      notifyError(error);
      // The admin may have just turned off ticket creation
      await queryClient.invalidateQueries({ queryKey: extensionFeaturesQueryKey });
    }
  };

  return (
    <>
      <PageHeader icon={<TicketIcon />} title={t("Tickets.SupportTitle")} description={t("Tickets.SupportDescription")} />

      <DataTable
        queryKey={["tickets", "mine"]}
        load={(query) => ticketsApi.list(query)}
        columns={columns}
        rowKey={(ticket) => ticket.id}
        toolbar={features.tickets.canCreate && (
          <Button onClick={() => { reset(); setOpen(true); }}>
            <PlusIcon />
            {t("Tickets.New")}
          </Button>
        )}
      />

      {!features.tickets.canCreate && (
        <p className="mt-4 text-sm text-gray-500 dark:text-gray-400">{t("Tickets.CreationDisabled")}</p>
      )}

      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent className="sm:max-w-xl">
          <DialogHeader>
            <DialogTitle>{t("Tickets.New")}</DialogTitle>
            <DialogDescription>{t("Tickets.NewDescription")}</DialogDescription>
          </DialogHeader>
          <form onSubmit={handleSubmit(create)} className="space-y-5" noValidate>
            <Field data-invalid={Boolean(errors.subject)}>
              <FieldLabel className="mb-1.5 block">{t("Tickets.Subject")}</FieldLabel>
              <Input
                maxLength={TICKET_SUBJECT_MAX}
                aria-invalid={errors.subject ? "true" : undefined}
                {...register("subject", {
                  validate: (value) => (value.trim().length >= 3 && value.trim().length <= TICKET_SUBJECT_MAX) || t("Tickets.SubjectHint"),
                })}
              />
              <FieldError errors={[errors.subject]} />
            </Field>
            <Field data-invalid={Boolean(errors.message)}>
              <FieldLabel className="mb-1.5 block">{t("Tickets.Message")}</FieldLabel>
              <Textarea
                rows={6}
                maxLength={TICKET_MESSAGE_MAX}
                aria-invalid={errors.message ? "true" : undefined}
                {...register("message", { validate: (value) => value.trim().length > 0 || t("Tickets.MessageHint") })}
              />
              <FieldError errors={[errors.message]} />
            </Field>
            <DialogFooter className="mx-0 mb-0 p-0">
              <Button type="button" variant="outline" onClick={() => setOpen(false)}>{t("Common.Cancel")}</Button>
              <Button type="submit" disabled={isSubmitting}>{t("Tickets.Create")}</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}

export default function SupportPage() {
  return (
    <FeatureGate feature="tickets">
      <SupportTickets />
    </FeatureGate>
  );
}
