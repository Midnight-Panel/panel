import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { Field, FieldLabel } from "@/components/ui/field";
import { Input } from "@/components/ui/input";
import { ArchiveIcon } from "@/icons";
import { formatBytes } from "@/lib/format";
import { useState } from "react";
import type { ArchiveOperationProgress } from "@/api/server-files";

export interface ExtractUploadSettings {
  autoExtract: boolean;
  targetFolder: string;
  conflictMode: "overwrite" | "skip" | "rename";
}

interface UploadExtractPromptProps {
  open: boolean;
  fileName: string;
  currentDirectory: string;
  onConfirm: (settings: ExtractUploadSettings) => void;
  onUploadOnly: () => void;
  onCancel: () => void;
}

export function UploadExtractPrompt({ open, fileName, currentDirectory, onConfirm, onUploadOnly, onCancel }: UploadExtractPromptProps) {
  const [autoExtract, setAutoExtract] = useState(true);
  const [targetFolder, setTargetFolder] = useState(currentDirectory || "/");
  const [conflictMode, setConflictMode] = useState<"overwrite" | "skip" | "rename">("overwrite");

  return (
    <Dialog open={open} onOpenChange={(val) => !val && onCancel()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <ArchiveIcon className="size-5 text-brand-500" />
            Archiv hochladen & entpacken
          </DialogTitle>
          <DialogDescription>
            Die Datei <strong>{fileName}</strong> ist ein Archiv. Möchtest du sie nach dem Upload automatisch auf dem Server entpacken?
          </DialogDescription>
        </DialogHeader>

        <div className="space-y-4 py-2">
          <label className="flex items-center gap-2 text-sm font-medium text-gray-800 dark:text-white">
            <Checkbox checked={autoExtract} onCheckedChange={(val) => setAutoExtract(Boolean(val))} />
            Nach dem Hochladen entpacken
          </label>

          {autoExtract && (
            <>
              <Field>
                <FieldLabel>Zielordner</FieldLabel>
                <Input value={targetFolder} onChange={(e) => setTargetFolder(e.target.value)} />
              </Field>

              <Field>
                <FieldLabel>Konfliktbehandlung bei vorhandenen Dateien</FieldLabel>
                <select
                  value={conflictMode}
                  onChange={(e) => setConflictMode(e.target.value as any)}
                  className="w-full rounded-lg border border-gray-300 bg-white p-2 text-sm dark:border-gray-700 dark:bg-gray-900"
                >
                  <option value="overwrite">Vorhandene Dateien überschreiben</option>
                  <option value="skip">Vorhandene Dateien überspringen</option>
                  <option value="rename">Automatisch umbenennen (Dateiname (1))</option>
                </select>
              </Field>
            </>
          )}
        </div>

        <DialogFooter className="flex flex-wrap items-center justify-end gap-2">
          <Button type="button" variant="ghost" onClick={onCancel}>
            Abbrechen
          </Button>
          <Button type="button" variant="outline" onClick={onUploadOnly}>
            Nur hochladen
          </Button>
          <Button type="button" onClick={() => onConfirm({ autoExtract, targetFolder, conflictMode })}>
            {autoExtract ? "Hochladen & Entpacken" : "Hochladen"}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

interface CompressSelectionDialogProps {
  open: boolean;
  selectedCount: number;
  onCompress: (archiveName: string) => void;
  onCancel: () => void;
}

export function CompressSelectionDialog({ open, selectedCount, onCompress, onCancel }: CompressSelectionDialogProps) {
  const [name, setName] = useState(`archive-${new Date().toISOString().slice(0, 10)}.zip`);

  return (
    <Dialog open={open} onOpenChange={(val) => !val && onCancel()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>Auswahl komprimieren</DialogTitle>
          <DialogDescription>
            Fasse die {selectedCount} markierten Dateien und Ordner in einer neuen ZIP-Datei zusammen.
          </DialogDescription>
        </DialogHeader>

        <Field className="py-2">
          <FieldLabel>Name der ZIP-Datei</FieldLabel>
          <Input value={name} onChange={(e) => setName(e.target.value)} />
        </Field>

        <DialogFooter>
          <Button variant="outline" onClick={onCancel}>
            Abbrechen
          </Button>
          <Button onClick={() => onCompress(name)}>
            Archiv erstellen
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}

interface ArchiveProgressModalProps {
  open: boolean;
  title: string;
  progress: ArchiveOperationProgress | null;
  onCancel: () => void;
  onClose: () => void;
}

export function ArchiveProgressModal({ open, title, progress, onCancel, onClose }: ArchiveProgressModalProps) {
  if (!open || !progress) return null;

  const isRunning = progress.status === "running";
  const isDone = progress.status === "completed";
  const isFailed = progress.status === "failed";
  const isCancelled = progress.status === "cancelled";

  const percent =
    progress.totalFiles > 0
      ? Math.min(100, Math.round((progress.processedFiles / progress.totalFiles) * 100))
      : isDone
      ? 100
      : 0;

  return (
    <Dialog open={open} onOpenChange={(val) => !val && !isRunning && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            <ArchiveIcon className="size-5 text-brand-500" />
            {title}
          </DialogTitle>
          <DialogDescription>
            {isRunning && "Operation läuft... bitte warten."}
            {isDone && `${progress.processedFiles.toLocaleString()} Dateien erfolgreich verarbeitet (${formatBytes(progress.processedBytes)}).`}
            {isFailed && `Fehler: ${progress.errorMessage ?? "Unbekannter Fehler"}`}
            {isCancelled && "Vorgang wurde abgebrochen."}
          </DialogDescription>
        </DialogHeader>

        <div className="space-y-3 py-3">
          <div className="h-2 w-full overflow-hidden rounded-full bg-gray-100 dark:bg-white/10">
            <div
              className={`h-full transition-all duration-300 ${
                isFailed ? "bg-red-500" : isCancelled ? "bg-gray-400" : isDone ? "bg-green-500" : "bg-brand-500"
              }`}
              style={{ width: `${percent}%` }}
            />
          </div>

          <div className="flex items-center justify-between text-xs text-gray-500 dark:text-gray-400">
            <span>
              {progress.processedFiles} {progress.totalFiles > 0 ? `/ ${progress.totalFiles} Dateien` : "Dateien"}
            </span>
            <span>{percent}%</span>
          </div>
        </div>

        <DialogFooter>
          {isRunning ? (
            <Button variant="destructive" onClick={onCancel}>
              Abbrechen
            </Button>
          ) : (
            <Button onClick={onClose}>Schließen</Button>
          )}
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
