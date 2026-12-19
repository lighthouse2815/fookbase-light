import { useEffect, useState } from 'react';
import { AppState, Image } from 'react-native';
import { useQuery } from '@tanstack/react-query';
import { useVideoPlayer, VideoView, type VideoContentFit } from 'expo-video';
import { useAuth } from '../auth/AuthProvider';
import { apiRequest } from '../api/client';
import type { MediaReadUrl } from '../api/media';
import { ErrorNotice, Loading } from './ui';

function Video({ url, height, nativeControls, borderRadius, contentFit }: { url: string; height: number; nativeControls: boolean; borderRadius: number; contentFit: VideoContentFit }) {
  const player = useVideoPlayer(url);
  useEffect(() => {
    const listener = AppState.addEventListener('change', state => { if (state !== 'active') player.pause(); });
    return () => listener.remove();
  }, [player]);
  return <VideoView player={player} style={{ height, width: '100%', borderRadius }} nativeControls={nativeControls} contentFit={contentFit} />;
}
export function MediaView({ path, media, height, nativeControls = true, borderRadius = 12, contentFit = 'contain' }: ({ path: string; media?: never } | { path?: never; media: Pick<MediaReadUrl, 'url' | 'mediaType'> }) & { height?: number; nativeControls?: boolean; borderRadius?: number; contentFit?: VideoContentFit }) {
  const { session } = useAuth();
  const [imageFailed, setImageFailed] = useState(false);
  useEffect(() => setImageFailed(false), [path, media?.url]);
  const query = useQuery({ queryKey: ['media', session?.user.id, path], queryFn: () => apiRequest<MediaReadUrl>(path!), enabled: path !== undefined, staleTime: 0 });
  const resolvedMedia = media ?? query.data;
  if (query.error) return <ErrorNotice error={query.error} retry={() => void query.refetch()} />;
  if (!resolvedMedia) return <Loading />;
  if (imageFailed) return <ErrorNotice error={new Error('Không tải được ảnh.')} retry={() => { setImageFailed(false); if (path) void query.refetch(); }} />;
  const mediaHeight = height ?? (resolvedMedia.mediaType.toLowerCase() === 'video' ? 300 : 280);
  return resolvedMedia.mediaType.toLowerCase() === 'video' ? <Video key={resolvedMedia.url} url={resolvedMedia.url} height={mediaHeight} nativeControls={nativeControls} borderRadius={borderRadius} contentFit={contentFit} /> : <Image accessibilityLabel="Ảnh đính kèm" source={{ uri: resolvedMedia.url }} style={{ width: '100%', height: mediaHeight, borderRadius }} resizeMode="contain" onError={() => setImageFailed(true)} />;
}
