import { createFileRoute } from "@tanstack/react-router";
import { DataManagementGuard } from "@/components/admin/data-management-guard";
import { ImeDataPage } from "@/components/admin/ime-data-page";

// Feature 205 Slice A: IME (بورس کالا) physical trades — producer mapping and data coverage.
export const Route = createFileRoute("/admin_/data/ime")({
  component: DataImeRoute,
});

function DataImeRoute() {
  return <DataManagementGuard>{() => <ImeDataPage />}</DataManagementGuard>;
}
