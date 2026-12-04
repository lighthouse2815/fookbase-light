import { useQuery } from '@tanstack/react-query';
import { router } from 'expo-router';
import { resolveProfileImageUrl, usersApi } from '../api/users';
import { useAuth } from '../auth/AuthProvider';
import { Avatar, Button, Card, Label } from './ui';
import { View } from 'react-native';
import type { PropsWithChildren } from 'react';
export function UserCard({ userId, profile, children }: PropsWithChildren<{
  userId: string;
  profile?: { displayName: string; avatarUrl: string | null } | null;
}>) {
  const { session } = useAuth();
  const user = useQuery({
    queryKey: ['user', session?.user.id, userId],
    queryFn: () => usersApi.getById(userId),
    enabled: profile === undefined,
  });
  const identity = profile === undefined ? user.data : profile;
  const displayName = identity?.displayName ?? 'Thành viên';
  const avatarUrl = identity?.avatarUrl ? resolveProfileImageUrl(identity.avatarUrl) : null;
  return <Card style={userCardStyles.card}>
    <View style={userCardStyles.identity}>
      <Avatar label={displayName} uri={avatarUrl} size={48} />
      <Label style={{ flex: 1, fontWeight: '800' }} numberOfLines={1}>{displayName}</Label>
    </View>
    <View style={userCardStyles.actions}><Button compact secondary title="Xem trang cá nhân" onPress={() => router.push(`/profile/${userId}`)} />{children}</View>
  </Card>;
}

const userCardStyles = {
  card: { gap: 11 },
  identity: { flexDirection: 'row' as const, alignItems: 'center' as const, gap: 10 },
  actions: { flexDirection: 'row' as const, flexWrap: 'wrap' as const, gap: 7 },
};
