import { api } from "@/api/client";
import { SectionCard } from "@/components/shared/section-card";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Field, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { KeyIcon, PlusIcon, TrashBinIcon } from "@/icons";
import { useConfirm } from "@/lib/confirm";
import { notifyError, notifySuccess } from "@/lib/notify";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useForm } from "react-hook-form";

interface SshKey {
  id: number;
  name: string;
  keyType: string;
  fingerprint: string;
  createdAt: string;
  lastUsedAt: string | null;
}

interface NewKeyFormValues {
  name: string;
  publicKey: string;
}

export default function AccountSshKeysPage() {
  const queryClient = useQueryClient();
  const confirm = useConfirm();
  const [openModal, setOpenModal] = useState(false);

  const { data: keys = [], isLoading } = useQuery<SshKey[]>({
    queryKey: ["account", "ssh-keys"],
    queryFn: () => api.get<SshKey[]>("/api/account/ssh-keys"),
  });

  const form = useForm<NewKeyFormValues>({
    defaultValues: { name: "", publicKey: "" },
  });

  const addMutation = useMutation({
    mutationFn: (values: NewKeyFormValues) => api.post("/api/account/ssh-keys", values),
    onSuccess: () => {
      notifySuccess("SSH-Schlüssel hinzugefügt");
      queryClient.invalidateQueries({ queryKey: ["account", "ssh-keys"] });
      setOpenModal(false);
      form.reset();
    },
    onError: (err) => notifyError(err),
  });

  const deleteMutation = useMutation({
    mutationFn: (id: number) => api.delete(`/api/account/ssh-keys/${id}`),
    onSuccess: () => {
      notifySuccess("SSH-Schlüssel entfernt");
      queryClient.invalidateQueries({ queryKey: ["account", "ssh-keys"] });
    },
    onError: (err) => notifyError(err),
  });

  const handleDelete = async (key: SshKey) => {
    if (
      await confirm({
        title: "SSH-Schlüssel löschen",
        message: `Möchtest du den Schlüssel '${key.name}' wirklich entfernen? SFTP-Verbindungen mit diesem Schlüssel sind danach nicht mehr möglich.`,
        confirmLabel: "Löschen",
        cancelLabel: "Abbrechen",
      })
    ) {
      deleteMutation.mutate(key.id);
    }
  };

  return (
    <div className="space-y-6">
      <SectionCard
        icon={<KeyIcon />}
        title="SSH-Schlüssel"
        description="Verwalte deine öffentlichen SSH-Schlüssel für den sicheren, passwortlosen SFTP-Zugang zu all deinen Servern."
      >
        <div className="mb-4 flex justify-end">
          <Button onClick={() => setOpenModal(true)}>
            <PlusIcon className="size-4" />
            Schlüssel hinzufügen
          </Button>
        </div>

        {keys.length === 0 && !isLoading ? (
          <div className="rounded-xl border border-dashed border-gray-200 p-8 text-center text-sm text-gray-500 dark:border-gray-800 dark:text-gray-400">
            Noch keine SSH-Schlüssel hinterlegt. Füge einen Schlüssel hinzu, um dich ohne Passwort via SFTP zu verbinden.
          </div>
        ) : (
          <ul className="divide-y divide-gray-100 rounded-xl border border-gray-100 dark:divide-white/5 dark:border-gray-800">
            {keys.map((k) => (
              <li key={k.id} className="flex items-center justify-between p-4">
                <div>
                  <h5 className="font-semibold text-gray-900 dark:text-white">{k.name}</h5>
                  <p className="mt-0.5 font-mono text-xs text-gray-500 dark:text-gray-400">{k.fingerprint}</p>
                  <p className="mt-1 text-[11px] text-gray-400">
                    Hinzugefügt: {new Date(k.createdAt).toLocaleDateString()} &middot; Zuletzt genutzt:{" "}
                    {k.lastUsedAt ? new Date(k.lastUsedAt).toLocaleDateString() : "Nie"}
                  </p>
                </div>
                <Button size="icon-sm" variant="ghost" onClick={() => handleDelete(k)} aria-label="Schlüssel löschen">
                  <TrashBinIcon className="size-4 text-red-500" />
                </Button>
              </li>
            ))}
          </ul>
        )}
      </SectionCard>

      <Dialog open={openModal} onOpenChange={setOpenModal}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>Öffentlichen SSH-Schlüssel hinzufügen</DialogTitle>
            <DialogDescription>
              Füge den öffentlichen Teil deines Schlüssels (z. B. aus <code className="font-mono">~/.ssh/id_ed25519.pub</code>) ein.
            </DialogDescription>
          </DialogHeader>

          <form onSubmit={form.handleSubmit((v) => addMutation.mutate(v))} className="space-y-4">
            <Field>
              <FieldLabel>Bezeichnung</FieldLabel>
              <Input placeholder="z. B. MacBook Pro" {...form.register("name", { required: true })} />
            </Field>

            <Field>
              <FieldLabel>Öffentlicher Schlüssel (OpenSSH-Format)</FieldLabel>
              <Textarea
                rows={4}
                placeholder="ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAI... benutzer@geraet"
                {...form.register("publicKey", { required: true })}
              />
            </Field>

            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setOpenModal(false)}>
                Abbrechen
              </Button>
              <Button type="submit" disabled={addMutation.isPending}>
                Schlüssel speichern
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  );
}
