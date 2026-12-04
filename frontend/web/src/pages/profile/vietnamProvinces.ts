function toProvinceOption(name: string) {
  const unaccentedName = name.normalize('NFD').replace(/\p{Mark}/gu, '').replaceAll('Đ', 'D').replaceAll('đ', 'd')
  return { name, searchLabel: unaccentedName === name ? undefined : unaccentedName }
}

// Offline fallback from Appendix I of Decision 19/2025/QĐ-TTg.
export const fallbackVietnamProvinces = [
  'An Giang',
  'Bắc Ninh',
  'Cà Mau',
  'Cần Thơ',
  'Cao Bằng',
  'Đà Nẵng',
  'Đắk Lắk',
  'Điện Biên',
  'Đồng Nai',
  'Đồng Tháp',
  'Gia Lai',
  'Hà Nội',
  'Hà Tĩnh',
  'Hải Phòng',
  'Huế',
  'Hưng Yên',
  'Khánh Hòa',
  'Lai Châu',
  'Lâm Đồng',
  'Lạng Sơn',
  'Lào Cai',
  'Nghệ An',
  'Ninh Bình',
  'Phú Thọ',
  'Quảng Ngãi',
  'Quảng Ninh',
  'Quảng Trị',
  'Sơn La',
  'Tây Ninh',
  'Thái Nguyên',
  'Thanh Hóa',
  'Thành phố Hồ Chí Minh',
  'Tuyên Quang',
  'Vĩnh Long',
].map(toProvinceOption)

export async function getVietnamProvinces(signal: AbortSignal) {
  const response = await fetch('https://provinces.open-api.vn/api/v2/p/?depth=1', {
    signal,
    credentials: 'omit',
    referrerPolicy: 'no-referrer',
  })
  if (!response.ok) throw new Error(`Province Open API returned HTTP ${response.status}`)

  const provinces: unknown = await response.json()
  if (!Array.isArray(provinces) || provinces.length === 0) throw new Error('Province Open API returned no provinces')

  return provinces.map(({ name }) => {
    if (typeof name !== 'string' || !name.trim()) throw new Error('Province Open API returned an invalid province name')
    const displayName = name === 'Thành phố Hồ Chí Minh' ? name : name.replace(/^(Tỉnh|Thành phố) /u, '')
    return toProvinceOption(displayName)
  }).sort((left, right) => left.name.localeCompare(right.name, 'vi'))
}
