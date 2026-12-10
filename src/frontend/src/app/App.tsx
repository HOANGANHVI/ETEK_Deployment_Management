import { BrowserRouter } from "react-router-dom";
import { AppProviders } from "./providers/AppProviders";
import { AppRoutes } from "./routes/AppRoutes";
import { SysRoutes } from "../features/sys/SysApp";
import { DATA_SOURCE, type DataSource } from "../shared/config";

/**
 * "demo": the Phase 1A sample-data app (unchanged). "sys": real data from the ETEK backend only.
 * The two never mix and there is no automatic fallback between them.
 */
export function App({ source = DATA_SOURCE }: { source?: DataSource }) {
  if (source === "sys") return <BrowserRouter><SysRoutes /></BrowserRouter>;
  return (
    <AppProviders>
      <AppRoutes />
    </AppProviders>
  );
}
