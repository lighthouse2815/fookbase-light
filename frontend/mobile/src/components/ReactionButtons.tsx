import { View } from 'react-native'
import { Button, styles } from './ui'

export const reactionLabels = {
  like: 'Thích', love: 'Yêu thích', haha: 'Haha', wow: 'Wow', sad: 'Buồn', angry: 'Phẫn nộ',
}
export type Reaction = keyof typeof reactionLabels

export function ReactionButtons({ value, onSelect, disabled }: {
  value: string | null | undefined
  onSelect: (reaction: Reaction) => void
  disabled?: boolean
}) {
  return <View style={styles.row}>{(Object.keys(reactionLabels) as Reaction[]).map(reaction =>
    <Button key={reaction} title={reactionLabels[reaction]} compact secondary={value !== reaction} disabled={disabled}
      onPress={() => onSelect(reaction)} />
  )}</View>
}
