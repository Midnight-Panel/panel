import { ApiError } from "@/api/client";
import { serverFilesApi } from "@/api/server-files";
import { useQueryClient } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { filesQueryKey } from "./utils";

export type UploadStatus = "queued" | "uploading" | "done" | "error" | "cancelled";

export interface UploadItem {
  id: number;
  name: string;
  directory: string;
  size: number;
  loaded: number;
  status: UploadStatus;
  error?: string;
}

const CONCURRENCY = 3;

interface QueuedUpload {
  id: number;
  file: File;
  directory: string;
  displayName: string;
  onDone?: (file: File, directory: string) => Promise<void> | void;
}

function resolveFileTarget(baseDirectory: string, file: File): { targetDir: string; displayName: string } {
  const relPath = (((file as any).relativePath as string | undefined) || file.webkitRelativePath || file.name).replace(/\\/g, "/");
  if (relPath.includes("/")) {
    const segments = relPath.split("/").filter(Boolean);
    segments.pop(); // Remove file name
    if (segments.length > 0) {
      const subFolder = segments.join("/");
      const normalizedBase = baseDirectory.replace(/\/+$/, "");
      const combined = `${normalizedBase}/${subFolder}`.replace(/\/+/g, "/");
      const targetDir = combined.startsWith("/") ? combined : `/${combined}`;
      return { targetDir, displayName: relPath };
    }
  }
  const cleanBase = baseDirectory.replace(/\/+$/, "");
  return { targetDir: cleanBase || "/", displayName: file.name };
}

/** Upload queue with per file progress and folder path preservation */
export function useUploads(uuid: string) {
  const queryClient = useQueryClient();
  const [items, setItems] = useState<UploadItem[]>([]);
  const queue = useRef<QueuedUpload[]>([]);
  const controllers = useRef(new Map<number, AbortController>());
  const active = useRef(0);
  const nextId = useRef(1);

  const update = (id: number, patch: Partial<UploadItem>) =>
    setItems((list) => list.map((item) => (item.id === id ? { ...item, ...patch } : item)));

  const run = async ({ id, file, directory, onDone }: QueuedUpload) => {
    const controller = new AbortController();
    controllers.current.set(id, controller);
    update(id, { status: "uploading" });

    let lastUpdate = 0;

    try {
      await serverFilesApi.upload(
        uuid,
        directory,
        file,
        (loaded) => {
          const now = performance.now();
          if (now - lastUpdate < 100 && loaded < file.size) return;
          lastUpdate = now;
          update(id, { loaded });
        },
        controller.signal,
      );

      update(id, { status: "done", loaded: file.size });
      void queryClient.invalidateQueries({ queryKey: filesQueryKey(uuid) });

      if (onDone) {
        try {
          await onDone(file, directory);
        } catch (callbackErr) {
          console.error("Fehler in onDone-Callback nach Upload:", callbackErr);
        }
      }
    } catch (error) {
      if (error instanceof DOMException && error.name === "AbortError") {
        update(id, { status: "cancelled" });
      } else {
        update(id, { status: "error", error: error instanceof ApiError || error instanceof Error ? error.message : String(error) });
      }
    } finally {
      controllers.current.delete(id);
    }
  };

  const pump = () => {
    while (active.current < CONCURRENCY && queue.current.length > 0) {
      const next = queue.current.shift()!;
      active.current++;
      void run(next).finally(() => {
        active.current--;
        pump();
      });
    }
  };

  const add = (
    files: File[],
    baseDirectory: string,
    onDone?: (file: File, directory: string) => Promise<void> | void,
  ) => {
    if (files.length === 0) return;

    const added: QueuedUpload[] = files.map((file) => {
      const { targetDir, displayName } = resolveFileTarget(baseDirectory, file);
      return {
        id: nextId.current++,
        file,
        directory: targetDir,
        displayName,
        onDone,
      };
    });

    queue.current.push(...added);
    setItems((list) => [
      ...list,
      ...added.map(({ id, displayName, directory, file }) => ({
        id,
        name: displayName,
        directory,
        size: file.size,
        loaded: 0,
        status: "queued" as const,
      })),
    ]);
    pump();
  };

  const cancel = (id: number) => {
    const queued = queue.current.findIndex((item) => item.id === id);

    if (queued >= 0) {
      queue.current.splice(queued, 1);
      update(id, { status: "cancelled" });
    } else {
      controllers.current.get(id)?.abort();
    }
  };

  const cancelAll = () => {
    for (const item of queue.current) update(item.id, { status: "cancelled" });
    queue.current = [];
    for (const controller of controllers.current.values()) controller.abort();
  };

  const clearFinished = () => setItems((list) => list.filter((item) => item.status === "queued" || item.status === "uploading"));

  return { items, add, cancel, cancelAll, clearFinished };
}
