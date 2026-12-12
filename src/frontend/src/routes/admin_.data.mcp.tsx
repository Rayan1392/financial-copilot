import { createFileRoute } from "@tanstack/react-router";
import { DataManagementGuard } from "@/components/admin/data-management-guard";
import { DataToolsMcpPage } from "@/components/admin/data-tools-mcp-page";

// Feature 204: clients and call audit of the private Sapio MCP server.
export const Route = createFileRoute("/admin_/data/mcp")({
  component: DataMcpRoute,
});

function DataMcpRoute() {
  return <DataManagementGuard>{() => <DataToolsMcpPage />}</DataManagementGuard>;
}
