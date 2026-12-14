import { createFileRoute } from "@tanstack/react-router";
import { DataManagementGuard } from "@/components/admin/data-management-guard";
import { FundMappingPage } from "@/components/admin/fund-mapping-page";

// Feature 206: «نگاشت صندوق‌ها» — funds and the security names in their portfolios with their symbol mappings.
export const Route = createFileRoute("/admin_/data/fund-mapping")({
  component: DataFundMappingRoute,
});

function DataFundMappingRoute() {
  return <DataManagementGuard>{() => <FundMappingPage />}</DataManagementGuard>;
}
