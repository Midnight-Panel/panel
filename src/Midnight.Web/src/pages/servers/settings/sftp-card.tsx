import { DefinitionList, SectionCard } from "@/components/shared/section-card";
import { Button } from "@/components/ui/button";
import { useT } from "@/i18n";
import { ChevronDownIcon, ChevronUpIcon, FolderIcon } from "@/icons";
import { useState, type ReactNode } from "react";
import { CopyButton } from "../components/badges";

interface SftpCardProps {
  nodeFqdn: string;
  sftpPort: number;
  username: string;
  hostFingerprint?: string;
  isNodeOffline?: boolean;
}

export function SftpSettingsCard({ nodeFqdn, sftpPort, username, hostFingerprint, isNodeOffline }: SftpCardProps) {
  const { t } = useT();
  const [showGuide, setShowGuide] = useState(false);
  const sftpUrl = `sftp://${username}@${nodeFqdn}:${sftpPort}`;

  const rows: Array<[string, ReactNode]> = [
    [
      "SFTP-Host",
      <span key="host" className="inline-flex items-center gap-1.5 font-mono text-xs">
        {nodeFqdn}
        <CopyButton text={nodeFqdn} />
      </span>,
    ],
    [
      "Port",
      <span key="port" className="inline-flex items-center gap-1.5 font-mono text-xs">
        {sftpPort}
        <CopyButton text={sftpPort.toString()} />
      </span>,
    ],
    [
      "Benutzername",
      <span key="user" className="inline-flex items-center gap-1.5 font-mono text-xs">
        {username}
        <CopyButton text={username} />
      </span>,
    ],
    [
      "Host-Fingerprint",
      <span key="fingerprint" className="truncate font-mono text-[11px] text-gray-500 dark:text-gray-400" title={hostFingerprint ?? "Auf Node hinterlegt"}>
        {hostFingerprint ?? "SHA256:Ed25519/RSA (auf Node hinterlegt)"}
      </span>,
    ],
  ];

  return (
    <SectionCard icon={<FolderIcon />} title={t("Servers.Sftp")} description={t("Servers.SftpHint")}>
      {isNodeOffline && (
        <div className="mb-4 rounded-xl border border-red-500/20 bg-red-500/10 p-3 text-xs text-red-500 dark:text-red-400">
          SFTP-Dienst auf der Node zurzeit nicht erreichbar oder Port geschlossen.
        </div>
      )}

      <DefinitionList rows={rows} />

      <div className="mt-4 flex flex-wrap gap-2">
        <Button size="sm" variant="outline" onClick={() => { window.location.href = sftpUrl; }}>
          <FolderIcon className="size-4" />
          Verbindung öffnen
        </Button>
        <Button size="sm" variant="ghost" onClick={() => setShowGuide(!showGuide)}>
          {showGuide ? <ChevronUpIcon className="size-4" /> : <ChevronDownIcon className="size-4" />}
          Anleitung (FileZilla / WinSCP)
        </Button>
      </div>

      {showGuide && (
        <div className="mt-4 space-y-3 rounded-xl border border-gray-100 bg-gray-50/50 p-4 text-xs dark:border-gray-800 dark:bg-white/[0.02]">
          <div>
            <h5 className="font-semibold text-gray-900 dark:text-white">FileZilla:</h5>
            <ol className="mt-1 list-decimal space-y-1 ps-4 text-gray-600 dark:text-gray-400">
              <li>Servermanager &rarr; Neuer Server &rarr; Protokoll: <strong>SFTP</strong>.</li>
              <li>Server: <code className="font-mono">{nodeFqdn}</code> &middot; Port: <code className="font-mono">{sftpPort}</code>.</li>
              <li>Benutzer: <code className="font-mono">{username}</code>.</li>
              <li>Verbindungsart: <em>Schlüsseldatei</em> (bei 2FA-Konten zwingend erforderlich) oder <em>Normal</em> (Passwort).</li>
            </ol>
          </div>
          <div>
            <h5 className="font-semibold text-gray-900 dark:text-white">WinSCP:</h5>
            <ol className="mt-1 list-decimal space-y-1 ps-4 text-gray-600 dark:text-gray-400">
              <li>Übertragungsprotokoll: <strong>SFTP</strong> wählen.</li>
              <li>Rechnername: <code className="font-mono">{nodeFqdn}</code> &middot; Port: <code className="font-mono">{sftpPort}</code>.</li>
              <li>Benutzername: <code className="font-mono">{username}</code>.</li>
              <li>Bei 2FA-Konten unter <em>Erweitert &rarr; SSH &rarr; Authentifizierung</em> den privaten SSH-Schlüssel hinterlegen.</li>
            </ol>
          </div>
        </div>
      )}
    </SectionCard>
  );
}
