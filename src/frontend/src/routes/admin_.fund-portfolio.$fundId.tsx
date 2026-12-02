import { createFileRoute } from "@tanstack/react-router";
import { DataManagementGuard } from "@/components/admin/data-management-guard";
import { FundAdminDetailPage } from "@/components/admin/fund-admin-detail-page";

export const Route = createFileRoute("/admin_/fund-portfolio/$fundId")({
  component: FundAdminDetailRoute,
});

function FundAdminDetailRoute() {
  const { fundId } = Route.useParams();
  return <DataManagementGuard>{() => <FundAdminDetailPage fundId={fundId} />}</DataManagementGuard>;
}
