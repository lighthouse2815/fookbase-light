import { Alert } from 'react-native';
import { friendsApi } from '../api/friends';
import type { UserProfile } from '../api/users';
import { Button } from './ui';
export function FriendActions({ profile, pending, run }: { profile: UserProfile; pending: boolean; run: (fn: () => Promise<unknown>) => void }) {
  const { userId, friendshipState, requestId } = profile;
  switch (friendshipState) {
    case 'none': return <Button title="Kết bạn" disabled={pending} onPress={() => run(() => friendsApi.sendRequest(userId))} />;
    case 'request_received':
      if (!requestId) return null;
      return <><Button title="Chấp nhận" disabled={pending} onPress={() => run(() => friendsApi.acceptRequest(requestId))} /><Button title="Từ chối" secondary disabled={pending} onPress={() => run(() => friendsApi.declineRequest(requestId))} /></>;
    case 'request_sent':
      if (!requestId) return null;
      return <Button title="Hủy lời mời" secondary disabled={pending} onPress={() => run(() => friendsApi.cancelRequest(requestId))} />;
    case 'friends': return <Button title="Hủy kết bạn" secondary disabled={pending} onPress={() => Alert.alert('Hủy kết bạn?', 'Bạn có thể gửi lại lời mời sau.', [{ text: 'Giữ lại', style: 'cancel' }, { text: 'Hủy kết bạn', style: 'destructive', onPress: () => run(() => friendsApi.unfriend(userId)) }])} />;
    default: return null;
  }
}
