import { Alert, AppState, FlatList, KeyboardAvoidingView, Modal, Platform, ScrollView, View, type ViewToken } from 'react-native';
import { SafeAreaView } from 'react-native-safe-area-context';
import { useCallback, useEffect, useRef, useState } from 'react';
import { router, useLocalSearchParams } from 'expo-router';
import { useIsFocused } from 'expo-router/react-navigation';
import { HubConnectionState } from '@microsoft/signalr';
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { messengerApi, type Message } from '../../api/messages';
import { pickMedia, uploadMedia, type PickedMedia } from '../../api/media';
import { useAuth } from '../../auth/AuthProvider';
import { Button, Card, ErrorNotice, Field, Label, Loading, Screen, styles, useTheme } from '../../components/ui';
import { MediaView } from '../../components/MediaView';
import { PickedMediaPreview } from '../../components/PickedMediaPreview';
import { ReactionButtons, reactionLabels, type Reaction } from '../../components/ReactionButtons';
import { useSessionDraft } from '../../features/drafts/sessionDraft';
import { confirmDiscard, useDraftLeave } from '../../features/drafts/useDraftLeave';
import { useMessagesHub } from '../../realtime/RealtimeProvider';

const emptyDraft = {
  text: '', file: null as PickedMedia | null, uploadedId: null as string | null,
  reply: null as { id: string; preview: string } | null,
};
const maximumMessageLength = 5000;

function messagePreview(message: Message) {
  if (message.deletedAtUtc) return 'Tin nhắn đã thu hồi';
  return message.content || (message.story ? 'Đã trả lời tin' : 'Tệp đính kèm');
}

export default function ConversationScreen() {
  const { conversationId } = useLocalSearchParams<{ conversationId: string }>();
  const { session } = useAuth();
  return <ConversationContent key={`${session?.user.id}:${conversationId}`} />;
}

function ConversationContent() {
  const theme = useTheme();
  const { conversationId } = useLocalSearchParams<{ conversationId: string }>();
  const { session } = useAuth();
  const currentUserId = session?.user.id;
  const cache = useQueryClient();
  const hub = useMessagesHub();
  const [draft, setDraft, discard, current] = useSessionDraft(currentUserId, `conversation:${conversationId}`, emptyDraft);
  const { text, file, reply } = draft;
  const [error, setError] = useState<unknown>(null);
  const [progress, setProgress] = useState('');
  const [showSearch, setShowSearch] = useState(false);
  const [searchInput, setSearchInput] = useState('');
  const [term, setTerm] = useState('');
  const [target, setTarget] = useState<Message | null>(null);
  const [editing, setEditing] = useState<string | null>(null);
  const [typing, setTyping] = useState(false);
  const lastTyping = useRef(0);
  const sending = useRef(false);
  const picking = useRef(false);
  const conversation = useQuery({ queryKey: ['conversation', currentUserId, conversationId], queryFn: () => messengerApi.conversation(conversationId) });
  const query = useInfiniteQuery({
    queryKey: ['messages', currentUserId, conversationId], initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }) => messengerApi.messages(conversationId, pageParam),
    getNextPageParam: page => page.hasMore ? page.nextCursor ?? undefined : undefined,
  });
  const searching = showSearch && !!term;
  const search = useQuery({
    queryKey: ['message-search', currentUserId, conversationId, term],
    queryFn: () => messengerApi.searchMessages(conversationId, term), enabled: searching && !!conversation.data,
  });
  const messages = Array.from(new Map(query.data?.pages.flatMap(page => page.items).map(message => [message.id, message])).values())
    .sort((first, second) => first.createdAtUtc.localeCompare(second.createdAtUtc) || first.id.localeCompare(second.id));
  const focused = useIsFocused();
  const [appState, setAppState] = useState(AppState.currentState);
  const [visibleIds, setVisibleIds] = useState<string[]>([]);
  const [readError, setReadError] = useState<unknown>(null);
  const [reading, setReading] = useState(false);
  const [confirmed, setConfirmed] = useState<Message | null>(null);
  const readLock = useRef(false);
  const mounted = useRef(true);
  const viewabilityConfig = useRef({ itemVisiblePercentThreshold: 60, minimumViewTime: 500 }).current;
  const onViewableItemsChanged = useCallback(({ viewableItems }: { viewableItems: ViewToken<Message>[] }) => {
    setVisibleIds(viewableItems.filter(token => token.isViewable).map(token => token.item.id));
  }, []);

  useEffect(() => {
    mounted.current = true;
    const listener = AppState.addEventListener('change', setAppState);
    return () => { mounted.current = false; listener.remove(); };
  }, []);

  useEffect(() => {
    setTyping(false);
    if (!hub || !focused || appState !== 'active') return;
    let timer: ReturnType<typeof setTimeout> | undefined;
    const receive = (event: { conversationId: string; senderUserId: string; isTyping: boolean }) => {
      if (event.conversationId !== conversationId || event.senderUserId === currentUserId) return;
      clearTimeout(timer);
      setTyping(event.isTyping);
      if (event.isTyping) timer = setTimeout(() => setTyping(false), 4000);
    };
    hub.on('TypingChanged', receive);
    return () => { hub.off('TypingChanged', receive); clearTimeout(timer); };
  }, [hub, conversationId, currentUserId, focused, appState]);

  const candidate = messages.filter(message => visibleIds.includes(message.id) && message.senderUserId !== currentUserId).at(-1);
  useEffect(() => {
    if (searching || !focused || appState !== 'active' || !currentUserId || !candidate ||
      (confirmed && (candidate.createdAtUtc < confirmed.createdAtUtc || (candidate.createdAtUtc === confirmed.createdAtUtc && candidate.id <= confirmed.id))) ||
      readLock.current || readError) return;
    readLock.current = true;
    setReading(true);
    void messengerApi.read(conversationId, candidate.id).then(() => {
      if (!mounted.current) return;
      setConfirmed(candidate);
      void cache.invalidateQueries({ queryKey: ['conversations'] });
    }).catch(value => { if (mounted.current) setReadError(value); }).finally(() => {
      readLock.current = false;
      if (mounted.current) setReading(false);
    });
  }, [focused, appState, currentUserId, candidate?.id, candidate?.createdAtUtc, confirmed, reading, readError, conversationId, cache, searching]);

  const send = useMutation({
    mutationFn: async () => {
      if (!current()) throw new Error('Phiên đăng nhập đã thay đổi.');
      let id = draft.uploadedId;
      if (file && !id) {
        setProgress('Đang tải tệp đính kèm…');
        id = await uploadMedia(file);
        if (!current()) throw new Error('Phiên đăng nhập đã thay đổi.');
        setDraft(previous => ({ ...previous, uploadedId: id }));
      }
      if (!current()) throw new Error('Phiên đăng nhập đã thay đổi.');
      setProgress('Đang gửi tin…');
      const message = await messengerApi.send(conversationId, text, id ? [id] : [], reply?.id);
      discard();
      return message;
    },
    onSuccess: () => cache.invalidateQueries(),
    onError: () => { if (current()) void query.refetch(); },
    onSettled: () => { sending.current = false; if (mounted.current) setProgress(''); },
  });
  const action = useMutation({
    mutationFn: (work: () => Promise<unknown>) => work(),
    onSuccess: () => {
      setTarget(null);
      setEditing(null);
      return cache.invalidateQueries();
    },
  });
  useDraftLeave(Boolean(text || file || reply), send.isPending);

  const write = (value: string) => {
    setDraft(previous => ({ ...previous, text: value }));
    const now = Date.now();
    if (!value.trim() || !focused || appState !== 'active' || hub?.state !== HubConnectionState.Connected || now - lastTyping.current < 1500) return;
    lastTyping.current = now;
    void hub.invoke('Typing', conversationId).catch(() => {});
  };
  const selectMessage = (message: Message) => {
    action.reset();
    setEditing(null);
    setTarget(message);
  };
  const targetReaction = target?.reactions?.find(reaction => reaction.userId === currentUserId)?.type;
  const selectedIsMine = target?.senderUserId === currentUserId;
  if ((conversation.error && !conversation.data) || (query.error && !query.data)) return <Screen>
    <ErrorNotice error={conversation.error || query.error} retry={() => { void conversation.refetch(); void query.refetch(); }} />
  </Screen>;

  return <SafeAreaView edges={['bottom', 'left', 'right']} style={{ flex: 1, backgroundColor: theme.bg }}>
    <KeyboardAvoidingView style={{ flex: 1 }} behavior={Platform.OS === 'ios' ? 'padding' : undefined} keyboardVerticalOffset={90}>
      <View style={{ padding: 12, gap: 8 }}>
        <Label title>{conversation.data?.title ?? 'Trò chuyện'}</Label>
        <View style={styles.row}>
          <Button secondary compact title="Thành viên và cài đặt" onPress={() => router.push({ pathname: '/conversations/members', params: { id: conversationId } })} />
          <Button secondary compact title={showSearch ? 'Đóng tìm kiếm' : 'Tìm tin nhắn'} onPress={() => {
            setShowSearch(!showSearch);
            setTerm('');
            setVisibleIds([]);
          }} />
        </View>
        {showSearch && <>
          <Field label="Nội dung cần tìm" value={searchInput} onChangeText={setSearchInput} returnKeyType="search" onSubmitEditing={() => setTerm(searchInput.trim())} />
          <Button title="Tìm trong cuộc trò chuyện" compact disabled={!searchInput.trim()} onPress={() => setTerm(searchInput.trim())} />
        </>}
      </View>
      {(conversation.error || query.error) && <ErrorNotice error={conversation.error || query.error} retry={() => {
        if (conversation.error) void conversation.refetch();
        if (query.isFetchNextPageError) void query.fetchNextPage();
        else if (query.error) void query.refetch();
      }} />}
      {!!readError && <ErrorNotice error={readError} retry={() => setReadError(null)} />}
      {searching && search.error && <ErrorNotice error={search.error} retry={() => void search.refetch()} />}
      <FlatList inverted maintainVisibleContentPosition={{ minIndexForVisible: 0 }} onViewableItemsChanged={onViewableItemsChanged}
        viewabilityConfig={viewabilityConfig} style={{ flex: 1 }} contentContainerStyle={styles.screen} keyboardShouldPersistTaps="handled"
        data={searching ? [...(search.data ?? [])].sort((first, second) => second.createdAtUtc.localeCompare(first.createdAtUtc)) : [...messages].reverse()}
        keyExtractor={message => message.id}
        ListEmptyComponent={(searching ? search.isPending : query.isPending) ? <Loading /> : <Label muted>{searching ? 'Không có tin nhắn phù hợp.' : 'Chưa có tin nhắn.'}</Label>}
        ListFooterComponent={!searching && query.hasNextPage ? <Button secondary title="Tin nhắn trước" disabled={query.isFetchingNextPage} onPress={() => void query.fetchNextPage()} /> : null}
        refreshing={searching ? search.isRefetching : query.isRefetching} onRefresh={() => void (searching ? search.refetch() : query.refetch())}
        renderItem={({ item: message }) => <Card>
          <Label muted>{message.senderUserId === currentUserId ? 'Bạn' : 'Thành viên'} · {new Date(message.createdAtUtc).toLocaleString('vi-VN')}{message.editedAtUtc && !message.deletedAtUtc ? ' · Đã sửa' : ''}</Label>
          {!message.deletedAtUtc && message.replyTo && <Label muted>↪ {message.replyTo.isDeleted ? 'Tin nhắn đã thu hồi' : message.replyTo.content ?? 'Tệp đính kèm'}</Label>}
          {(message.deletedAtUtc || message.content) && <Label>{messagePreview(message)}</Label>}
          {!message.deletedAtUtc && message.story && <Button secondary compact disabled={!message.story.isAvailable} title={message.story.isAvailable ? 'Mở tin được trả lời' : 'Tin đã hết hạn'} onPress={() => router.push(`/stories/${message.story!.storyId}`)} />}
          {!message.deletedAtUtc && message.attachments.map(attachment => <MediaView key={attachment.mediaId} path={`/api/messages/media/${attachment.mediaId}/read-url`} />)}
          {!message.deletedAtUtc && !!message.reactions?.length && <Label muted>{message.reactions.map(reaction => reactionLabels[reaction.type as Reaction] ?? reaction.type).join(' · ')}</Label>}
          {message.readAtUtc && <Label muted>Đã đọc</Label>}
          {!message.deletedAtUtc && <Button title="Thao tác với tin nhắn" compact secondary onPress={() => selectMessage(message)} />}
        </Card>} />
      {typing && <Label muted style={{ paddingHorizontal: 12 }}>Có người đang nhập…</Label>}
      <View style={{ padding: 12, gap: 8 }}>
        {reply && <View style={styles.row}>
          <Label muted numberOfLines={1} style={{ flex: 1 }}>Đang trả lời · {reply.preview}</Label>
          <Button title="Hủy trả lời" secondary compact disabled={send.isPending} onPress={() => setDraft(previous => ({ ...previous, reply: null }))} />
        </View>}
        <Field label="Tin nhắn" multiline maxLength={maximumMessageLength} value={text} onChangeText={write} editable={!send.isPending} style={{ maxHeight: 100 }} />
        {file && <><PickedMediaPreview key={file.uri} file={file} /><Button title={`Bỏ ${file.name}`} secondary onPress={() => setDraft(previous => ({ ...previous, file: null, uploadedId: null }))} disabled={send.isPending} /></>}
        <View style={styles.row}>
          <Button title="Đính kèm" secondary disabled={send.isPending} onPress={() => {
            if (picking.current || sending.current) return;
            picking.current = true;
            setError(null);
            void pickMedia().then(value => {
              if (value && !sending.current) setDraft(previous => ({ ...previous, file: value, uploadedId: null }));
            }).catch(setError).finally(() => { picking.current = false; });
          }} />
          <Button title={send.isPending ? 'Đang gửi…' : 'Gửi'} disabled={send.isPending || (!text.trim() && !file)} onPress={() => {
            if (sending.current || picking.current) return;
            sending.current = true;
            setError(null);
            send.mutate();
          }} />
        </View>
        {!!progress && <Label>{progress}</Label>}
        {(text || file || reply) && <Button title="Bỏ bản nháp" secondary disabled={send.isPending} onPress={() => confirmDiscard(() => { discard(); send.reset(); setError(null); })} />}
        {!!(send.error || error) && <ErrorNotice error={send.error || error} />}
        {send.error && <Label muted>Kiểm tra tin nhắn mới trước khi gửi lại để tránh gửi trùng.</Label>}
      </View>
    </KeyboardAvoidingView>
    <Modal visible={!!target} transparent animationType="fade" onRequestClose={() => { if (!action.isPending) setTarget(null); }}>
      <KeyboardAvoidingView behavior={Platform.OS === 'ios' ? 'padding' : undefined} style={{ flex: 1, justifyContent: 'center', padding: 20, backgroundColor: '#00000080' }}>
        {target && <Card style={{ maxHeight: '90%' }}>
          <ScrollView keyboardShouldPersistTaps="handled" contentContainerStyle={{ gap: 10 }}>
            <Label title>Thao tác với tin nhắn</Label>
            {editing === null ? <>
              <Label numberOfLines={3}>{messagePreview(target)}</Label>
              <Button title="Trả lời" disabled={action.isPending || send.isPending} onPress={() => {
                setDraft(previous => ({ ...previous, reply: { id: target.id, preview: messagePreview(target) } }));
                setTarget(null);
                setShowSearch(false);
                setTerm('');
              }} />
              <ReactionButtons value={targetReaction} disabled={action.isPending} onSelect={reaction => action.mutate(() =>
                reaction === targetReaction ? messengerApi.removeReaction(target.id) : messengerApi.react(target.id, reaction))} />
              {selectedIsMine && target.type === 'text' && target.content && <Button title="Sửa tin nhắn" secondary disabled={action.isPending} onPress={() => setEditing(target.content)} />}
              {selectedIsMine && <Button title="Thu hồi tin nhắn" danger disabled={action.isPending} onPress={() => Alert.alert('Thu hồi tin nhắn?', undefined, [
                { text: 'Hủy', style: 'cancel' }, { text: 'Thu hồi', style: 'destructive', onPress: () => action.mutate(async () => {
                  await messengerApi.unsend(target.id);
                  if (reply?.id === target.id) setDraft(previous => ({ ...previous, reply: null }));
                }) },
              ])} />}
            </> : <>
              <Field label="Nội dung mới" value={editing} onChangeText={setEditing} multiline maxLength={maximumMessageLength} editable={!action.isPending} />
              <Button title="Lưu chỉnh sửa" disabled={action.isPending || !editing.trim()} onPress={() => action.mutate(() => messengerApi.edit(target.id, editing.trim()))} />
              <Button title="Hủy chỉnh sửa" secondary disabled={action.isPending} onPress={() => setEditing(null)} />
            </>}
            {action.error && <ErrorNotice error={action.error} />}
            <Button title="Đóng" secondary disabled={action.isPending} onPress={() => setTarget(null)} />
          </ScrollView>
        </Card>}
      </KeyboardAvoidingView>
    </Modal>
  </SafeAreaView>;
}
