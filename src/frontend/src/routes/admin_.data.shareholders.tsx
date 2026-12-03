import { createFileRoute } from "@tanstack/react-router";
import { DataManagementGuard } from "@/components/admin/data-management-guard";
import { MajorShareholdersPage } from "@/components/admin/major-shareholders-page";

export const Route = createFileRoute("/admin_/data/shareholders")({
  component: DataShareholdersRoute,
});

function DataShareholdersRoute() {
  return <DataManagementGuard>{() => <MajorShareholdersPage />}</DataManagementGuard>;
}
