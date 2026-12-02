import { createFileRoute } from "@tanstack/react-router";
import { DataManagementGuard } from "@/components/admin/data-management-guard";
import { FundPortfolioAdminPage } from "@/components/admin/fund-portfolio-admin-page";

export const Route = createFileRoute("/admin_/fund-portfolio/")({
  component: FundPortfolioAdminRoute,
});

function FundPortfolioAdminRoute() {
  return <DataManagementGuard>{() => <FundPortfolioAdminPage />}</DataManagementGuard>;
}
