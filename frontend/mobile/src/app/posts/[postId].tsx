import { useRef, useState } from 'react'
import { Alert, type ScrollView, View } from 'react-native'
import { useLocalSearchParams } from 'expo-router'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { postsApi, type Comment } from '../../api/posts'
import { useAuth } from '../../auth/AuthProvider'
import { Button, Card, ErrorNotice, Field, Label, Loading, Screen, styles } from '../../components/ui'
import { PostCard } from '../../components/PostCard'
import { ReactionButtons, reactionLabels, type Reaction } from '../../components/ReactionButtons'

export default function PostDetail() {
  const { postId } = useLocalSearchParams<{ postId: string }>()
  const { session } = useAuth()
  const cache = useQueryClient()
  const scrollRef = useRef<ScrollView>(null)
  const composerOffset = useRef(0)
  const [text, setText] = useState('')
  const [reply, setReply] = useState<Comment | null>(null)
  const [editing, setEditing] = useState<{ id: string; text: string } | null>(null)
  const [reactionTarget, setReactionTarget] = useState<string | null>(null)
  const post = useQuery({ queryKey: ['post', session?.user.id, postId], queryFn: () => postsApi.getById(postId) })
  const comments = useInfiniteQuery({
    queryKey: ['comments', session?.user.id, postId], initialPageParam: 0,
    queryFn: ({ pageParam }) => postsApi.getComments(postId, pageParam),
    getNextPageParam: page => page.items.length && page.offset + page.items.length < page.total ? page.offset + page.items.length : undefined,
  })
  const action = useMutation({ mutationFn: (work: () => Promise<unknown>) => work(), onSuccess: () => cache.invalidateQueries() })
  const busy = action.isPending
  const items = comments.data?.pages.flatMap(page => page.items) ?? []

  if (post.error) return <Screen><ErrorNotice error={post.error} retry={() => void post.refetch()} /></Screen>
  return <Screen scrollRef={scrollRef}>
    {post.isPending ? <Loading /> : post.data && <PostCard post={post.data} detail />}
    {post.data && <View onLayout={event => { composerOffset.current = event.nativeEvent.layout.y }}><Card>
      {reply && <View style={styles.row}>
        <Label muted>Trả lời {reply.author?.displayName ?? 'bình luận'}</Label>
        <Button title="Hủy trả lời" compact secondary disabled={busy} onPress={() => setReply(null)} />
      </View>}
      <Field label={reply ? 'Viết câu trả lời' : 'Viết bình luận'} multiline value={text} onChangeText={setText} editable={!busy} />
      <Button title={reply ? 'Gửi câu trả lời' : 'Gửi bình luận'} disabled={busy || !text.trim()} onPress={() => action.mutate(async () => {
        await postsApi.createComment(postId, text.trim(), reply?.parentCommentId ?? reply?.id)
        setText('')
        setReply(null)
      })} />
      {action.error && <ErrorNotice error={action.error} />}
    </Card></View>}
    {comments.isPending && <Loading />}
    {comments.error && <ErrorNotice error={comments.error} retry={() => void comments.refetch()} />}
    {items.map(comment => <Card key={comment.id} style={comment.parentCommentId ? { marginLeft: 16 } : undefined}>
      <Label>{comment.author?.displayName ?? 'Thành viên'}</Label>
      {editing?.id === comment.id ? <>
        <Field label="Sửa bình luận" value={editing.text} onChangeText={value => setEditing({ id: comment.id, text: value })} multiline editable={!busy} />
        <View style={styles.row}>
          <Button title="Lưu" compact disabled={busy || !editing.text.trim()} onPress={() => action.mutate(async () => {
            await postsApi.updateComment(comment.id, editing.text.trim())
            setEditing(null)
          })} />
          <Button title="Hủy" compact secondary disabled={busy} onPress={() => setEditing(null)} />
        </View>
      </> : <Label>{comment.content}</Label>}
      <Label muted>{new Date(comment.createdAtUtc).toLocaleString('vi-VN')}{comment.updatedAtUtc ? ' · Đã sửa' : ''}</Label>
      {!!Object.keys(comment.reactionCounts).length && <Label muted>{Object.entries(comment.reactionCounts)
        .map(([type, count]) => `${reactionLabels[type as Reaction] ?? type} ${count}`).join(' · ')}</Label>}
      <View style={styles.row}>
        <Button title="Trả lời" secondary compact disabled={busy} onPress={() => { setReply(comment); scrollRef.current?.scrollTo({ y: composerOffset.current, animated: true }) }} />
        <Button title={comment.viewerReaction ? reactionLabels[comment.viewerReaction as Reaction] ?? 'Cảm xúc' : 'Cảm xúc'} compact secondary disabled={busy}
          onPress={() => setReactionTarget(reactionTarget === comment.id ? null : comment.id)} />
        {comment.authorUserId === session?.user.id && editing?.id !== comment.id && <Button title="Sửa" compact secondary disabled={busy} onPress={() => setEditing({ id: comment.id, text: comment.content })} />}
        {comment.authorUserId === session?.user.id && <Button title="Xóa" compact danger disabled={busy} onPress={() => Alert.alert('Xóa bình luận?', undefined, [
          { text: 'Hủy', style: 'cancel' },
          { text: 'Xóa', style: 'destructive', onPress: () => action.mutate(async () => {
            await postsApi.deleteComment(comment.id)
            if (reply?.id === comment.id || reply?.parentCommentId === comment.id) setReply(null)
            if (editing?.id === comment.id) setEditing(null)
          }) },
        ])} />}
      </View>
      {reactionTarget === comment.id && <ReactionButtons value={comment.viewerReaction} disabled={busy} onSelect={reaction => action.mutate(async () => {
        if (comment.viewerReaction === reaction) await postsApi.removeCommentReaction(comment.id)
        else await postsApi.setCommentReaction(comment.id, reaction)
        setReactionTarget(null)
      })} />}
    </Card>)}
    {comments.hasNextPage && <Button title="Thêm bình luận" secondary onPress={() => void comments.fetchNextPage()} disabled={comments.isFetchingNextPage} />}
  </Screen>
}
