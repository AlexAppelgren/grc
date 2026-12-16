'use client';

import { AdminGate } from '@/components/admin/AdminGate';
import { SystemHealthScreen } from '@/components/console/SystemHealthScreen';

// System health (ADM-02): the worker's queue, the scheduled jobs and the events the worker
// gave up. The gate is the registry's own entry; the server's 403 on the three routes under
// /console/system-health, with `system.health` named, stays the enforcer.
export default function ConsoleSystemHealthPage() {
  return (
    <AdminGate id="console-system-health">
      <SystemHealthScreen />
    </AdminGate>
  );
}
