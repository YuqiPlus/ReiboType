import pinyinUrl from '../../assets/Pinyin.txt?url'
import japaneseUrl from '../../assets/JapaneseReadings.tsv.gz?url'

const segmenter = new Intl.Segmenter(undefined, { granularity: 'grapheme' })
export const graphemes = text => Array.from(segmenter.segment(text.normalize('NFC')), part => part.segment)
const han = /\p{Script=Han}/u
const kana = /[\p{Script=Hiragana}\p{Script=Katakana}ー]/u
const hanOrKana = /[\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}ー]/u
const hangul = /\p{Script=Hangul}/u
const dictionaries = {}

async function dictionaryFor(language) {
  const result = new Map()
  const response = await fetch(language === 'ja' ? japaneseUrl : pinyinUrl)
  if (!response.ok) throw new Error('读音词表加载失败。')
  let text
  if (language === 'ja') {
    const bytes = new Uint8Array(await response.arrayBuffer())
    // Some hosts serve the original .gz with Content-Encoding and the browser decodes it.
    text = bytes[0] === 0x1f && bytes[1] === 0x8b
      ? await new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'))).text()
      : new TextDecoder().decode(bytes)
  } else text = await response.text()
  for (const line of text.split(/\r?\n/u)) {
    if (language === 'ja') {
      const tab = line.indexOf('\t')
      if (tab > 0) result.set(line.slice(0, tab), line.slice(tab + 1))
    } else {
      const match = /^U\+([0-9A-F]+):\s*([^#]+)/iu.exec(line)
      if (!match) continue
      const keys = match[2].split(',').map(reading => reading.trim().normalize('NFD')
        .replaceAll('u\u0308', 'v').replace(/\p{Mark}/gu, ''))
        .filter(reading => /^[a-z]+$/u.test(reading))
      if (keys.length) result.set(String.fromCodePoint(parseInt(match[1], 16)), [...new Set(keys)])
    }
  }
  return result
}

export function loadReadings(language) {
  if (language !== 'zh' && language !== 'ja') return Promise.resolve(null)
  return dictionaries[language] ??= dictionaryFor(language).catch(error => {
    delete dictionaries[language]
    throw error
  })
}

const romanKana = new Map()
const kanaRows = [
  'あa いi うu えe おo かka きki くku けke こko さsa しshi すsu せse そso',
  'たta ちchi つtsu てte とto なna にni ぬnu ねne のno はha ひhi ふfu へhe ほho',
  'まma みmi むmu めme もmo やya ゆyu よyo らra りri るru れre ろro わwa をwo んnn',
  'がga ぎgi ぐgu げge ごgo ざza じji ずzu ぜze ぞzo だda ぢdi づdu でde どdo',
  'ばba びbi ぶbu べbe ぼbo ぱpa ぴpi ぷpu ぺpe ぽpo ゔvu',
  'ぁxa ぃxi ぅxu ぇxe ぉxo ゃxya ゅxyu ょxyo ゎxwa ゐwi ゑwe ー-',
]
for (const item of kanaRows.join(' ').split(' ')) romanKana.set(item[0], item.slice(1))
for (const item of 'きky ぎgy しsh じj ちch ぢdy にny ひhy びby ぴpy みmy りry'.split(' ')) {
  for (const [index, final] of [...'ゃゅょ'].entries()) romanKana.set(item[0] + final, item.slice(1) + 'auo'[index])
}
const loans = 'いぇye うぃwi うぇwe うぉwho しぇshe じぇje ちぇche てぃthi てゅthu でぃdhi でゅdhu ' +
  'とぅtwu どぅdwu つぁtsa つぃtsi つぇtse つぉtso ふぁfa ふぃfi ふぇfe ふぉfo ふゅfyu ' +
  'ゔぁva ゔぃvi ゔぇve ゔぉvo ゔゅvyu くぁkwa くぃkwi くぇkwe くぉkwo'
for (const item of loans.split(' ')) romanKana.set(item.slice(0, 2), item.slice(2))

function hiragana(text) {
  return text.normalize('NFKC').replace(/[\u30a1-\u30f6]/gu, letter => String.fromCharCode(letter.charCodeAt(0) - 0x60))
}

function kanaUnits(reading) {
  const units = []
  for (let i = 0; i < reading.length;) {
    const start = i
    let doubled = ''
    if (reading[i] === 'っ') {
      const next = romanKana.get(reading[i + 1])?.[0]
      if (next && !'aeioun'.includes(next)) {
        doubled = next
        i++
      } else {
        units.push({ end: ++i, keys: 'xtu' })
        continue
      }
    }
    const pair = romanKana.get(reading.slice(i, i + 2))
    const keys = pair ?? romanKana.get(reading[i]) ?? physicalText(reading.slice(i, i + 1))
    i = Math.max(start + 1, i + (pair && i + 1 < reading.length ? 2 : 1))
    units.push({ end: i, keys: doubled + keys })
  }
  return units
}

function japaneseWord(chars, start, dictionary) {
  for (let end = Math.min(chars.length, start + 14); end > start; end--) {
    const original = chars.slice(start, end).join('')
    const reading = dictionary?.get(original)
    if (reading) return { end, reading: hiragana(reading) }
  }
  return null
}

function writtenSpans(chars, start, end, reading) {
  const spans = []
  let cursor = 0
  for (let i = start; i < end;) {
    const first = i
    while (i < end && !kana.test(chars[i])) i++
    const kanjiEnd = i
    while (i < end && kana.test(chars[i])) i++
    const anchor = hiragana(chars.slice(kanjiEnd, i).join(''))
    const boundary = !anchor ? reading.length : i === end && reading.endsWith(anchor)
      ? reading.length - anchor.length : reading.indexOf(anchor, cursor + Number(kanjiEnd > first))
    if (boundary < cursor || (kanjiEnd > first ? boundary === cursor : boundary !== cursor)) return []
    if (kanjiEnd > first) spans.push({ end: kanjiEnd, readingEnd: boundary, ruby: reading.slice(cursor, boundary) })
    cursor = boundary
    for (let j = kanjiEnd; j < i; j++) {
      cursor += hiragana(chars[j]).length
      spans.push({ end: j + 1, readingEnd: cursor, ruby: '' })
    }
  }
  return cursor === reading.length ? spans : []
}

function japaneseGroups(chars, start, end, reading) {
  const units = kanaUnits(reading)
  const spans = writtenSpans(chars, start, end, reading)
  if (!spans.length) return [{ start, end, ruby: han.test(chars[start]) ? reading : '', keys: units.map(u => u.keys).join('') }]

  let from = start
  let keyIndex = 0
  let keys = ''
  let ruby = ''
  const groups = []
  for (const span of spans) {
    ruby += span.ruby
    while (keyIndex < units.length && units[keyIndex].end <= span.readingEnd) keys += units[keyIndex++].keys
    if (units[keyIndex - 1]?.end !== span.readingEnd) continue
    groups.push({ start: from, end: span.end, keys, ruby })
    from = span.end
    keys = ruby = ''
  }
  return groups
}

const initial = 'r R s e E f a q Q t T d w W c z x v g'.split(' ')
const vowels = 'k o i O j p u P h hk ho hl y n nj np nl b m ml l'.split(' ')
const finals = ' r R rt s sw sg e f fr fa fq ft fx fv fg a q qt t T d w c z x v g'.split(' ')
const compat = 'r R rt s sw sg e E f fr fa fq ft fx fv fg a q Q qt t T d w W c z x v g'.split(' ')
const onsetSounds = 'g kk n d tt r m b pp s ss - j jj ch k t p h'.split(' ')
const vowelSounds = 'a ae ya yae eo e yeo ye o wa wae oe yo u wo we wi yu eu ui i'.split(' ')
const finalSounds = '- k k k n n n t l k m l l l p l m p p t t ng t t k t p t'.split(' ')
const liaison = '- g kk ss n j n d r g m b ss t p r m b ss s ss - j ch k t p -'.split(' ')
const retained = { 3: 'k', 5: 'n', 9: 'l', 10: 'l', 11: 'l', 12: 'l', 13: 'l', 14: 'l', 18: 'p' }

function koreanSyllable(char) {
  const value = char.codePointAt(0) - 0xac00
  if (value < 0 || value >= 11172) return null
  const first = Math.floor(value / 588)
  const vowel = Math.floor(value / 28) % 21
  const last = value % 28
  return { onset: onsetSounds[first], vowel: vowelSounds[vowel],
    ending: char === '밟' ? 'p' : finalSounds[last], last, keys: initial[first] + vowels[vowel] + finals[last] }
}

function linkKorean(left, right, acrossSpace, writtenLeft, writtenRight) {
  if (!left.last) return
  if (right.onset === '-') {
    const insert = writtenRight === '잎' || writtenLeft + writtenRight === '색연' ||
      writtenLeft + writtenRight === '담요' ||
      (acrossSpace && writtenRight !== '있' && ['i', 'ya', 'yeo', 'yo', 'yu'].includes(right.vowel))
    if (insert) right.onset = 'n'
    else if (left.ending !== 'ng') {
      const neutral = acrossSpace || writtenRight === '옷' || writtenRight === '없' ||
        (writtenRight === '있' && writtenLeft !== '맛' && writtenLeft !== '멋')
      if (neutral) right.onset = { k: 'g', t: 'd', p: 'b', l: 'r', n: 'n', m: 'm' }[left.ending] ?? '-'
      else if (right.vowel === 'i' && [7, 13, 25].includes(left.last)) right.onset = left.last === 7 ? 'j' : 'ch'
      else right.onset = liaison[left.last]
      left.ending = neutral ? '-' : retained[left.last] ?? '-'
      return
    } else return
  }
  const aspiration = { g: 'k', d: 't', j: 'ch', s: 'ss' }
  if ([6, 15, 27].includes(left.last) && Object.hasOwn(aspiration, right.onset)) {
    right.onset = aspiration[right.onset]
    left.ending = left.last === 6 ? 'n' : left.last === 15 ? 'l' : '-'
    return
  }
  if (!acrossSpace && left.last === 9 && right.onset === 'g') {
    left.ending = 'l'
    right.onset = 'kk'
    return
  }
  const breath = { k: 'k', p: 'p', t: right.vowel === 'i' && !acrossSpace && [5, 7, 22, 23, 25].includes(left.last) ? 'ch' : 't' }
  if (right.onset === 'h' && Object.hasOwn(breath, left.ending)) {
    right.onset = breath[left.ending]
    left.ending = !acrossSpace && right.vowel === 'i' && [5, 9, 11, 14].includes(left.last) ? retained[left.last] : '-'
    return
  }
  if ((left.ending === 'l' && ['r', 'n'].includes(right.onset)) || (left.ending === 'n' && right.onset === 'r')) {
    left.ending = right.onset = 'l'
  } else {
    if (right.onset === 'r') right.onset = 'n'
    if (right.onset === 'n' || right.onset === 'm') {
      left.ending = { k: 'ng', p: 'm', t: 'n' }[left.ending] ?? left.ending
    } else if (['k', 't', 'p'].includes(left.ending)) {
      right.onset = { g: 'kk', d: 'tt', b: 'pp', s: 'ss', j: 'jj' }[right.onset] ?? right.onset
    }
  }
}

function koreanGroups(chars) {
  const syllables = chars.map(koreanSyllable)
  let previous = -1
  for (let i = 0; i < chars.length; i++) {
    if (!syllables[i]) {
      if (!/\s/u.test(chars[i])) previous = -1
      continue
    }
    if (previous >= 0) linkKorean(syllables[previous], syllables[i], i > previous + 1, chars[previous], chars[i])
    previous = i
  }
  return chars.map((char, start) => {
    const syllable = syllables[start]
    const value = char.codePointAt(0)
    const keys = syllable?.keys ?? compat[value - 0x3131] ?? vowels[value - 0x314f] ??
      initial[value - 0x1100] ?? vowels[value - 0x1161] ?? finals[value - 0x11a7] ?? physicalText(char)
    const reading = syllable ? (syllable.onset + syllable.vowel + syllable.ending).replaceAll('-', '') : ''
    return { start, end: start + 1, keys, reading }
  })
}

const punctuation = {
  '。': '.', '、': ',', '「': '[', '」': ']', '『': '[', '』': ']', '《': '<', '》': '>',
  '“': '"', '”': '"', '‘': "'", '’': "'", '…': '...', '—': '-', '–': '-', '・': '/',
}
function physicalText(char) {
  if (/\s/u.test(char)) return ' '
  const value = punctuation[char] ?? char.normalize('NFKC')
  return /^[ -~]+$/u.test(value) ? value : ''
}

export function annotate(text, language, dictionary) {
  const chars = graphemes(text)
  const groups = language === 'ko' ? koreanGroups(chars) : []
  if (language !== 'ko') {
    for (let start = 0; start < chars.length;) {
      const char = chars[start]
      if (language === 'ja' && han.test(char)) {
        const word = japaneseWord(chars, start, dictionary)
        if (word) {
          groups.push(...japaneseGroups(chars, start, word.end, word.reading))
          start = word.end
          continue
        }
      }
      if (language === 'ja' && kana.test(char)) {
        let end = start + 1
        while (end < chars.length && kana.test(chars[end])) end++
        groups.push(...japaneseGroups(chars, start, end, hiragana(chars.slice(start, end).join(''))))
        start = end
        continue
      }
      const readings = language === 'zh' ? dictionary?.get(char) : undefined
      groups.push({ start, end: start + 1, keys: readings?.[0] ?? physicalText(char), readings })
      start++
    }
  }
  let keyCount = 0
  for (const group of groups) {
    group.keyStart = keyCount
    keyCount += group.keys.length
    group.keyEnd = keyCount
  }
  return { chars, groups, keys: groups.map(group => group.keys).join('') }
}

export function isNative(char, language) {
  if (!char) return false
  return (language === 'zh' && han.test(char)) || (language === 'ja' && hanOrKana.test(char)) ||
    (language === 'ko' && hangul.test(char))
}

export function sameCharacter(expected, actual) {
  if (expected === actual) return true
  if (!expected || !actual) return false
  if (/^\s$/u.test(expected) && /^\s$/u.test(actual)) return true
  return /^\p{Punctuation}$/u.test(expected) && /^\p{Punctuation}$/u.test(actual) &&
    Boolean(physicalText(expected)) && physicalText(expected) === physicalText(actual)
}
