import { adminCoinsApi, coinBalanceQueryKey, useExtensionFeatures } from "@/api/extension-features";
import type { CoinBalance } from "@/api/types";
import { useAuth } from "@/auth/AuthContext";
import { DataTable, type DataTableColumn } from "@/components/shared/data-table";
import { FeatureGate } from "@/components/shared/feature-gate";
import { RequirePermission } from "@/components/shared/guards";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Field, FieldError, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { useT } from "@/i18n";
import { PencilIcon } from "@/icons";
import { notifyError, notifySuccess } from "@/lib/notify";
import { Permissions } from "@/lib/permissions";
import { cn } from "@/utils";
import { useQueryClient } from "@tanstack/react-query";
import { useState } from "react";

type Mode = "set" | "adjust";

function AdminCoins() {
  const { t, formatDate } = useT();
  const { can } = useAuth();
  const { features } = useExtensionFeatures();
  const queryClient = useQueryClient();
  const canWrite = can(Permissions.AdminCoinsWrite);
  const currency = features.coins.currencyName;

  const [editing, setEditing] = useState<CoinBalance | null>(null);
  const [mode, setMode] = useState<Mode>("adjust");
  const [amount, setAmount] = useState("");
  const [busy, setBusy] = useState(false);

  const parsed = Number(amount);
  const amountValid = amount.trim() !== "" && Number.isSafeInteger(parsed) && (mode === "adjust" ? parsed !== 0 : parsed >= 0);
  const preview = editing && amountValid ? (mode === "set" ? parsed : editing.balance + parsed) : null;

  const open = (entry: CoinBalance) => {
    setEditing(entry);
    setMode("adjust");
    setAmount("");
  };

  const save = async () => {
    if (!editing || !amountValid) return;

    setBusy(true);
    try {
      const result = await adminCoinsApi.update(editing.userId, { mode, amount: parsed });
      await queryClient.invalidateQueries({ queryKey: ["admin", "coins"] });
      await queryClient.invalidateQueries({ queryKey: coinBalanceQueryKey });
      notifySuccess(t("Coins.Updated", result.username, result.balance.toLocaleString()));
      setEditing(null);
    } catch (error) {
      notifyError(error);
    } finally {
      setBusy(false);
    }
  };

  const columns: DataTableColumn<CoinBalance>[] = [
    { key: "id", title: "ID", sortKey: "id", render: (entry) => <span className="text-gray-400">#{entry.userId}</span> },
    {
      key: "user", title: t("Common.User"), sortKey: "username",
      render: (entry) => <span className="font-medium text-gray-800 dark:text-white/90">{entry.username}</span>,
    },
    {
      key: "balance", title: currency, sortKey: "balance",
      render: (entry) => <span className="font-semibold text-gray-800 dark:text-white/90">{entry.balance.toLocaleString()}</span>,
    },
    { key: "updated", title: t("Coins.LastChange"), render: (entry) => formatDate(entry.updatedAt) },
    {
      key: "actions", title: "", align: "end",
      render: (entry) => canWrite && (
        <Button variant="ghost" size="icon-sm" onClick={() => open(entry)} aria-label={t("Coins.Edit")}>
          <PencilIcon />
        </Button>
      ),
    },
  ];

  return (
    <>
      <DataTable
        queryKey={["admin", "coins"]}
        load={(query) => adminCoinsApi.list(query)}
        columns={columns}
        rowKey={(entry) => entry.userId}
        title={t("Nav.Admin.Coins")}
        description={t("Coins.AdminDescription", currency)}
      />

      <Dialog open={editing !== null} onOpenChange={(value) => !value && setEditing(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("Coins.Edit")}</DialogTitle>
            <DialogDescription>
              {editing && t("Coins.EditDescription", editing.username, editing.balance.toLocaleString(), currency)}
            </DialogDescription>
          </DialogHeader>

          <form
            className="space-y-5"
            noValidate
            onSubmit={(event) => {
              event.preventDefault();
              void save();
            }}
          >
            <div className="flex w-fit items-center rounded-lg border border-gray-200 p-0.5 text-xs dark:border-gray-800">
              {(["adjust", "set"] as const).map((value) => (
                <button
                  key={value}
                  type="button"
                  onClick={() => setMode(value)}
                  className={cn(
                    "rounded-md px-2.5 py-1 font-medium transition-colors",
                    mode === value
                      ? "bg-brand-500 text-white"
                      : "text-gray-500 hover:text-gray-800 dark:text-gray-400 dark:hover:text-white",
                  )}
                >
                  {value === "adjust" ? t("Coins.ModeAdjust") : t("Coins.ModeSet")}
                </button>
              ))}
            </div>

            <Field data-invalid={amount !== "" && !amountValid}>
              <FieldLabel className="mb-1.5 block">
                {mode === "adjust" ? t("Coins.AdjustLabel") : t("Coins.SetLabel")}
              </FieldLabel>
              <Input
                type="number"
                step={1}
                min={mode === "set" ? 0 : undefined}
                value={amount}
                onChange={(event) => setAmount(event.target.value)}
                aria-invalid={amount !== "" && !amountValid ? "true" : undefined}
              />
              {amount !== "" && !amountValid && <FieldError errors={[{ message: t("Coins.AmountHint") }]} />}
              {preview !== null && (
                <p className={cn("mt-1.5 text-xs", preview < 0 ? "text-red-500" : "text-gray-500 dark:text-gray-400")}>
                  {t("Coins.Preview", preview.toLocaleString(), currency)}
                </p>
              )}
            </Field>

            <DialogFooter className="mx-0 mb-0 p-0">
              <Button type="button" variant="outline" onClick={() => setEditing(null)}>{t("Common.Cancel")}</Button>
              <Button type="submit" disabled={busy || !amountValid || (preview !== null && preview < 0)}>{t("Common.Save")}</Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}

export default function AdminCoinsPage() {
  return (
    <RequirePermission permission={Permissions.AdminCoinsRead}>
      <FeatureGate feature="coins">
        <AdminCoins />
      </FeatureGate>
    </RequirePermission>
  );
}
