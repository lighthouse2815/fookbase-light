import { useState } from 'react'
import { Platform, View } from 'react-native'
import DateTimePicker from '@expo/ui/community/datetime-picker'
import { router } from 'expo-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { eventsApi, type CreateEventDetails } from '../../api/events'
import { AppHeader, Button, Card, ErrorNotice, Field, Label, Screen, styles } from '../../components/ui'

function EventDateField({ label, value, fallback, onChange, disabled }: {
  label: string
  value: Date | null
  fallback: Date
  onChange: (value: Date | null) => void
  disabled: boolean
}) {
  const [mode, setMode] = useState<'date' | 'time' | null>(null)
  const date = value ?? fallback
  return <>
    <Label muted>{label}</Label>
    <Label>{value ? value.toLocaleString('vi-VN') : 'Chưa chọn thời gian'}</Label>
    <View style={styles.row}>
      <Button title="Chọn ngày" secondary compact disabled={disabled} onPress={() => setMode('date')} />
      <Button title="Chọn giờ" secondary compact disabled={disabled} onPress={() => setMode('time')} />
      {value && <Button title="Bỏ chọn" compact secondary disabled={disabled} onPress={() => { setMode(null); onChange(null) }} />}
    </View>
    {mode && <DateTimePicker key={mode} value={date} mode={mode} display={Platform.OS === 'ios' ? 'spinner' : 'default'} disabled={disabled} is24Hour
      onDismiss={() => setMode(null)} onValueChange={(_, selected) => {
        const next = new Date(date)
        if (mode === 'date') next.setFullYear(selected.getFullYear(), selected.getMonth(), selected.getDate())
        else next.setHours(selected.getHours(), selected.getMinutes(), 0, 0)
        onChange(next)
        if (Platform.OS !== 'ios') setMode(null)
      }} />}
    {mode && Platform.OS === 'ios' && <Button title="Xong" secondary compact onPress={() => { onChange(value ?? date); setMode(null) }} />}
  </>
}

export default function CreateEvent() {
  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [privacy, setPrivacy] = useState<CreateEventDetails['privacy']>('public')
  const [locationType, setLocationType] = useState<CreateEventDetails['locationType']>('physical')
  const [locationName, setLocationName] = useState('')
  const [address, setAddress] = useState('')
  const [onlineUrl, setOnlineUrl] = useState('')
  const [start, setStart] = useState<Date | null>(null)
  const [end, setEnd] = useState<Date | null>(null)
  const cache = useQueryClient()
  const create = useMutation({
    mutationFn: (status: 'draft' | 'published') => {
      if (!start || (end && end <= start)) throw new Error('Chọn thời gian bắt đầu và thời gian kết thúc sau khi bắt đầu.')
      if (locationType === 'online' && !/^https:\/\/[^/\s]+/i.test(onlineUrl.trim())) throw new Error('Nhập liên kết HTTPS của sự kiện.')
      return eventsApi.create({
        hostType: 'user', name: name.trim(), description: description.trim(), privacy, locationType,
        locationName: locationType === 'physical' ? locationName.trim() : undefined,
        address: locationType === 'physical' ? address.trim() : undefined,
        onlineUrl: locationType === 'online' ? onlineUrl.trim() : undefined,
        startsAtUtc: start.toISOString(), endsAtUtc: end?.toISOString(), status,
      })
    },
    onSuccess: event => {
      void cache.invalidateQueries({ queryKey: ['events'] })
      router.replace(`/events/${event.id}`)
    },
  })
  const disabled = create.isPending
  const fallback = new Date()
  fallback.setMinutes(0, 0, 0)
  fallback.setHours(fallback.getHours() + 1)
  return <Screen>
    <AppHeader title="Tạo sự kiện" />
    <Card>
      <Field label="Tên sự kiện" value={name} onChangeText={setName} editable={!disabled} />
      <Field label="Mô tả" value={description} onChangeText={setDescription} multiline editable={!disabled} />
      <Label muted>Quyền riêng tư</Label>
      <View style={styles.row}>
        <Button title="Công khai" compact secondary={privacy !== 'public'} disabled={disabled} onPress={() => setPrivacy('public')} />
        <Button title="Riêng tư" compact secondary={privacy !== 'private'} disabled={disabled} onPress={() => setPrivacy('private')} />
      </View>
      <Label muted>Hình thức</Label>
      <View style={styles.row}>
        <Button title="Trực tiếp" compact secondary={locationType !== 'physical'} disabled={disabled} onPress={() => setLocationType('physical')} />
        <Button title="Trực tuyến" compact secondary={locationType !== 'online'} disabled={disabled} onPress={() => setLocationType('online')} />
      </View>
      {locationType === 'physical' ? <>
        <Field label="Địa điểm" value={locationName} onChangeText={setLocationName} editable={!disabled} />
        <Field label="Địa chỉ" value={address} onChangeText={setAddress} editable={!disabled} />
      </> : <Field label="Liên kết HTTPS" value={onlineUrl} onChangeText={setOnlineUrl} autoCapitalize="none" keyboardType="url" editable={!disabled} />}
      <EventDateField label="Bắt đầu" value={start} fallback={fallback} onChange={setStart} disabled={disabled} />
      <EventDateField label="Kết thúc (không bắt buộc)" value={end} fallback={new Date((start ?? fallback).getTime() + 3_600_000)} onChange={setEnd} disabled={disabled} />
      <View style={styles.row}>
        <Button title="Công bố" disabled={disabled || !name.trim() || !start} onPress={() => create.mutate('published')} />
        <Button title="Lưu nháp" secondary disabled={disabled || !name.trim() || !start} onPress={() => create.mutate('draft')} />
      </View>
      {create.error && <ErrorNotice error={create.error} />}
    </Card>
  </Screen>
}
