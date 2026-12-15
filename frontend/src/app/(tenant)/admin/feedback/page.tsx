import { AdminGate } from '@/components/admin/AdminGate';
import { FeedbackTriageScreen } from '@/components/feedback/FeedbackScreens';

export default function FeedbackTriagePage() {
  return (
    <AdminGate id="admin-feedback">
      <FeedbackTriageScreen />
    </AdminGate>
  );
}
