import { createFileRoute } from "@tanstack/react-router";
import { DataManagementGuard } from "@/components/admin/data-management-guard";
import { TechnicalDataPage } from "@/components/admin/technical-data-page";

// Feature 199 phase 0: coverage report, history backfill runs and InsCode links of the technical data.
export const Route = createFileRoute("/admin_/data/technical")({
  component: DataTechnicalRoute,
});

function DataTechnicalRoute() {
  return <DataManagementGuard>{() => <TechnicalDataPage />}</DataManagementGuard>;
}
