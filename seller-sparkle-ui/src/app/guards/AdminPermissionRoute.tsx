import { Navigate } from "react-router-dom";
import { useAuth } from "@/app/guards/AuthContext";

export function AdminPermissionRoute({
  permission,
  children,
}: {
  permission?: string;
  children: React.ReactNode;
}) {
  const { user, isHydrating, hasPermission } = useAuth();

  if (isHydrating) return null;
  if (!user || user.role !== "admin") {
    return <Navigate to="/admin/login" replace />;
  }
  if (permission && !hasPermission(permission)) {
    return <Navigate to="/admin" replace />;
  }
  return <>{children}</>;
}
