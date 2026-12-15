import { MyFeedbackScreen } from '@/components/feedback/FeedbackScreens';
import { RequirePermission } from '@/shared/navigation/require-permission';

export default function MyFeedbackPage() {
  return (
    <RequirePermission anyOf={['feedback.create']}>
      <MyFeedbackScreen />
    </RequirePermission>
  );
}
