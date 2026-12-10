import { graphemes, isNative, sameCharacter } from './readings.js'

export function divide(lines) {
  const parts = []
  let part = []
  let size = 0
  for (const line of lines) {
    if (part.length && (part.length === 12 || size + line.text.length > 300)) {
      parts.push(part)
      part = []
      size = 0
    }
    part.push(line)
    size += line.text.length
  }
  if (part.length) parts.push(part)
  return parts
}

const ascii = /^[\da-z]$/iu
const letter = /^[a-z]$/iu

export function committedUnits(text, target, language) {
  const chars = graphemes(text)
  const units = []
  for (let offset = 0; offset < chars.length;) {
    let end = offset + 1
    const position = units.length
    const expected = target.chars[position]

    // Preserve alignment when an optional punctuation mark was omitted.
    if (expected && /^\p{Punctuation}$/u.test(expected) &&
        isNative(target.chars[position + 1], language) && chars[offset] === target.chars[position + 1]) {
      units.push(null)
    }

    if (letter.test(chars[offset]) && isNative(expected, language)) {
      while (end < chars.length && letter.test(chars[end])) end++
      if (language === 'zh') {
        const current = target.groups[position]?.readings ?? []
        const next = target.groups[position + 1]?.readings ?? []
        const run = chars.slice(offset, end).join('').toLowerCase()
        const match = current.filter(reading => {
          if (!run.startsWith(reading) || run.length === reading.length) return false
          const tail = run.slice(reading.length)
          return next.some(option => tail.startsWith(option) || (tail.length > 1 && option.startsWith(tail)))
        }).sort((a, b) => b.length - a.length)[0]
        if (match) end = offset + match.length
      }
    }
    units.push(chars.slice(offset, end).join(''))
    offset = end
  }
  return units
}

export function keyPreview(guide, position, typed, language) {
  let passed = 0
  const remaining = guide.groups.filter(group => group.end > position)
  const keyStart = remaining[0]?.keyStart ?? guide.keys.length
  let end = keyStart
  for (const group of remaining) {
    if (!group.keys) continue
    const sample = typed.slice(passed)
    const expected = group.keys
    if (!sample) return { keyStart, end: group.keyStart, mismatch: -1, next: expected[0] }
    let candidate = expected
    if (language === 'zh' && group.readings?.length > 1) {
      candidate = group.readings.find(option => sample.startsWith(option)) ??
        group.readings.find(option => option.startsWith(sample)) ?? expected
    }
    let count = 0
    while (count < Math.min(candidate.length, sample.length) &&
      (language === 'ko' ? sample[count] === candidate[count] : sample[count].toLowerCase() === candidate[count].toLowerCase())) count++
    if (count < candidate.length) {
      const mismatch = count < sample.length ? group.keyStart + Math.min(count, group.keys.length - 1) : -1
      return { keyStart, end: group.keyStart + Math.min(count, group.keys.length), mismatch, next: candidate[count] }
    }
    passed += count
    end = group.keyEnd
  }
  return { keyStart, end, mismatch: -1, next: undefined }
}

export function keyboardValue(event) {
  if (!event.ctrlKey && !event.metaKey && !event.altKey && /^Key[A-Z]$/u.test(event.code)) {
    const key = event.code.at(-1)
    return event.shiftKey ? key : key.toLowerCase()
  }
  return ''
}

export function checkUnits(guide, units) {
  return guide.chars.reduce((correct, char, index) => correct + Number(sameCharacter(char, units[index])), 0)
}

export function typingBlocks(guide, language) {
  if (language !== 'en') return guide.groups.map(group => [group])
  const blocks = []
  for (const group of guide.groups) {
    const char = guide.chars[group.start]
    if (/^\s+$/u.test(char) || !blocks.length || /^\s+$/u.test(guide.chars[blocks.at(-1)[0].start]) ||
        (!ascii.test(char) && blocks.at(-1).length > 18)) {
      blocks.push([group])
    } else blocks.at(-1).push(group)
  }
  return blocks
}

export const keyboardRows = ['1234567890', 'qwertyuiop', 'asdfghjkl', 'zxcvbnm']
export const keyLabel = key => key === ' ' ? '空格' : (key ?? '').toUpperCase()
export const physicalKey = key => ({
  '!': '1', '@': '2', '#': '3', '$': '4', '%': '5', '^': '6', '&': '7', '*': '8', '(': '9', ')': '0',
  '_': '-', '+': '=', '{': '[', '}': ']', '|': '\\', ':': ';', '"': "'", '<': ',', '>': '.', '?': '/',
})[key] ?? key?.toLowerCase()
