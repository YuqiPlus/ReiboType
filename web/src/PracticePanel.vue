<script setup>
import { computed, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import { annotate, loadReadings, sameCharacter } from './readings.js'
import { checkUnits, committedUnits, divide, keyboardRows, keyboardValue, keyLabel, keyPreview, physicalKey, typingBlocks } from './practice.js'
import { languages } from './materials.js'

const props = defineProps({
  article: { type: Object, required: true },
  split: Boolean,
  mode: { type: String, required: true },
  showKeyboard: Boolean,
})
const emit = defineEmits(['update:split', 'update:mode', 'update:showKeyboard'])
const textarea = ref(null)
const sourceBox = ref(null)
const optionsOpen = ref(false)
const dictionary = shallowRef(null)
const notice = ref('')
const busy = ref(true)
const part = ref(0)
const line = ref(0)
const units = ref([])
const composing = ref(false)
const raw = ref('')
const keyPosition = ref(0)
const wrongKey = ref(false)
const missedKeys = ref(0)
const previous = ref({})
const started = ref(0)
const now = ref(0)
let pressedBeforeComposition = ''

const keyMode = computed(() => props.mode === 'keys')
const parts = computed(() => props.split ? divide(props.article.lines) : [props.article.lines])
const lines = computed(() => parts.value[part.value] ?? parts.value[0])
const source = computed(() => lines.value[line.value] ?? lines.value[0])
const guide = computed(() => annotate(source.value.text, props.article.language, dictionary.value))
const blocks = computed(() => typingBlocks(guide.value, props.article.language))
const preview = computed(() => keyPreview(guide.value, units.value.length, composing.value ? raw.value : '', props.article.language))
const nextKey = computed(() => keyMode.value ? guide.value.keys[keyPosition.value] : preview.value.next)
const highlights = computed(() => {
  const key = nextKey.value
  return {
    label: !key ? (composing.value ? '选字上屏' : '—') : (/^[A-Z]$/u.test(key) ? 'Shift + ' : '') + keyLabel(key),
    physical: physicalKey(key),
  }
})
const current = computed(() => ({
  correct: keyMode.value ? keyPosition.value : checkUnits(guide.value, units.value),
  total: keyMode.value ? keyPosition.value + missedKeys.value : units.value.length,
}))
const complete = computed(() => keyMode.value
  ? Boolean(guide.value.keys.length) && keyPosition.value >= guide.value.keys.length
  : units.value.length >= guide.value.chars.length)
const stats = computed(() => Object.entries(previous.value).reduce((sum, [index, entry]) =>
  Number(index) === line.value ? sum : { total: sum.total + entry.total, correct: sum.correct + entry.correct },
  { ...current.value },
))
const elapsed = computed(() => Math.max(0, Math.floor((now.value - started.value) / 1000)))
const clock = computed(() => `${Math.floor(elapsed.value / 60)}:${String(elapsed.value % 60).padStart(2, '0')}`)
const accuracy = computed(() => stats.value.total ? Math.round(stats.value.correct * 100 / stats.value.total) + '%' : '—')
const speed = computed(() => elapsed.value > 0 ? Math.round(stats.value.correct * 60 / elapsed.value) : 0)
const progress = computed(() => {
  const inner = keyMode.value ? keyPosition.value / Math.max(1, guide.value.keys.length) :
    Math.min(units.value.length / Math.max(1, guide.value.chars.length), 1)
  return Math.round((line.value + inner) * 100 / lines.value.length)
})

onMounted(async () => {
  try { dictionary.value = await loadReadings(props.article.language) }
  catch {
    notice.value = '读音词表暂时无法加载，仍可用输入法跟打。'
    if (keyMode.value) emit('update:mode', 'ime')
  }
  finally {
    busy.value = false
    if (window.matchMedia('(hover: hover) and (pointer: fine)').matches) nextTick(() => textarea.value?.focus())
  }
})

const timer = setInterval(() => {
  if (started.value && (line.value < lines.value.length - 1 || !complete.value)) now.value = Date.now()
}, 250)
onUnmounted(() => clearInterval(timer))

function startClock() {
  if (!started.value) started.value = now.value = Date.now()
}

function clearLine() {
  units.value = []
  composing.value = false
  raw.value = ''
  pressedBeforeComposition = ''
  keyPosition.value = 0
  wrongKey.value = false
  missedKeys.value = 0
  if (textarea.value) textarea.value.value = ''
}

function reset(position = 0) {
  part.value = position
  line.value = 0
  previous.value = {}
  started.value = now.value = 0
  clearLine()
}

watch(() => [props.split, props.mode], () => reset())

// Keep the active character in view in the phone's scrollable passage.
// Scrolling only this element leaves the system keyboard and input field in place.
watch([part, line, keyPosition, () => units.value.length], () => {
  const box = sourceBox.value
  if (!box || box.scrollHeight <= box.clientHeight) return
  const active = box.querySelector('.source-char.current')?.closest('.word')
  if (!active) return
  const bounds = box.getBoundingClientRect()
  const word = active.getBoundingClientRect()
  const padding = 6
  if (word.top < bounds.top + padding) box.scrollTop += word.top - bounds.top - padding
  else if (word.bottom > bounds.bottom - padding) box.scrollTop += word.bottom - bounds.bottom + padding
}, { flush: 'post' })

function move(step) {
  const index = line.value + step
  if (composing.value || index < 0 || index >= lines.value.length) return
  previous.value[line.value] = current.value
  line.value = index
  clearLine()
  textarea.value?.focus()
}

function typeKey(key) {
  if (!nextKey.value) return
  startClock()
  wrongKey.value = key !== nextKey.value
  if (wrongKey.value) missedKeys.value++
  else keyPosition.value++
}

function syncKeyField(field) {
  const accepted = guide.value.keys.slice(0, keyPosition.value)
  if (field.value !== accepted) field.value = accepted
}

function applyInput(field) {
  if (keyMode.value) {
    // Android keyboards can replace a composing word without emitting printable keydown events.
    const text = field.value
    let unchanged = 0
    while (unchanged < keyPosition.value && text[unchanged] === guide.value.keys[unchanged]) unchanged++
    keyPosition.value = unchanged
    wrongKey.value = false
    for (const key of text.slice(unchanged)) typeKey(key)
    syncKeyField(field)
    return
  }
  if (field.value) startClock()
  units.value = committedUnits(field.value, guide.value, props.article.language)
}

function onInput(event) {
  if (keyMode.value || (!event.isComposing && !composing.value)) applyInput(event.target)
}

function beforeInput(event) {
  if (event.isComposing || composing.value || !event.cancelable) return
  if (event.inputType === 'insertLineBreak' || event.inputType === 'insertParagraph') {
    event.preventDefault()
    if (complete.value) move(1)
  }
}

function compositionStart() {
  if (keyMode.value) return
  startClock()
  composing.value = true
  raw.value = pressedBeforeComposition
  pressedBeforeComposition = ''
}

function compositionUpdate(event) {
  if (keyMode.value) return
  if (props.article.language === 'zh') {
    const pinyin = event.data.normalize('NFKC').replace(/[\s’']/gu, '')
    if (/^[a-z]+$/iu.test(pinyin)) raw.value = pinyin
    else if (!event.data) raw.value = ''
  }
}

function compositionEnd(event) {
  if (keyMode.value) return
  composing.value = false
  raw.value = ''
  const field = event.target
  queueMicrotask(() => {
    if (!composing.value && field === textarea.value) applyInput(field)
  })
}

function handleKey(event) {
  const letter = keyboardValue(event)
  if (keyMode.value) {
    if (event.isComposing || event.keyCode === 229) return
    if (event.ctrlKey || event.metaKey || event.altKey || event.key === 'Tab') return
    if (event.key === 'Enter' && complete.value) {
      event.preventDefault()
      move(1)
      return
    }
    if (event.key === 'Backspace') {
      event.preventDefault()
      keyPosition.value = Math.max(0, keyPosition.value - 1)
      wrongKey.value = false
      syncKeyField(event.target)
      return
    }
    const key = event.key.length === 1 ? event.key : letter
    if (!key) return
    event.preventDefault()
    typeKey(key)
    syncKeyField(event.target)
    return
  }
  if (composing.value || event.isComposing || event.keyCode === 229) {
    if (composing.value && event.key === 'Backspace') raw.value = raw.value.slice(0, -1)
    else if (composing.value && letter) raw.value += letter
    else if (!composing.value && letter) pressedBeforeComposition = letter
    return
  }
  if (event.key === 'Enter' && !event.ctrlKey && !event.metaKey) {
    event.preventDefault()
    if (complete.value) move(1)
  }
  if (letter) {
    pressedBeforeComposition = letter
    queueMicrotask(() => { pressedBeforeComposition = '' })
  }
}

function characterClass(index, group) {
  if (keyMode.value) {
    if (group.keyEnd <= keyPosition.value && group.keys) return 'correct'
    if (group.keyStart <= keyPosition.value && keyPosition.value < group.keyEnd) return 'current'
  } else {
    if (index < units.value.length) return sameCharacter(guide.value.chars[index], units.value[index]) ? 'correct' : 'incorrect'
    if (index === units.value.length) return 'current'
  }
  return ''
}

function hintClass(index, group) {
  const absolute = group.keyStart + index
  if (keyMode.value) return absolute < keyPosition.value ? 'lit' :
    absolute === keyPosition.value ? (wrongKey.value ? 'bad' : 'next') : ''
  if (absolute === preview.value.mismatch) return 'bad'
  if (absolute >= preview.value.keyStart && absolute < preview.value.end) return 'lit'
  return absolute === preview.value.end && nextKey.value ? 'next' : ''
}
</script>

<template>
  <div class="practice">
    <header class="practice-header">
      <div class="practice-name">
        <h1>{{ article.title }}</h1>
        <p>{{ languages[article.language].name }} <span aria-hidden="true">/</span> {{ article.category }}</p>
      </div>
      <button class="secondary practice-toggle" type="button" aria-controls="practice-options"
        :aria-expanded="optionsOpen" @click="optionsOpen = !optionsOpen">练习设置</button>
      <div id="practice-options" class="practice-options" :class="{ expanded: optionsOpen }">
        <label class="select-option">
          <span>输入模式</span>
          <select :value="mode" aria-label="输入模式" @change="emit('update:mode', $event.target.value)">
            <option value="ime">输入法跟打</option>
            <option value="keys" :disabled="Boolean(notice)">{{ languages[article.language].keys }}</option>
          </select>
        </label>
        <label class="check-option"><input type="checkbox" :checked="showKeyboard" @change="emit('update:showKeyboard', $event.target.checked)"> 屏幕键盘</label>
        <label class="check-option"><input type="checkbox" :checked="split" @change="emit('update:split', $event.target.checked)"> 分段练习</label>
      </div>
    </header>

    <div class="metrics" aria-label="练习统计">
      <div><span>速度</span><strong>{{ speed }}</strong><small>{{ keyMode ? '键/分' : '字/分' }}</small></div>
      <div><span>准确率</span><strong>{{ accuracy }}</strong></div>
      <div><span>用时</span><strong>{{ clock }}</strong></div>
      <div><span>进度</span><strong>{{ progress }}%</strong></div>
    </div>

    <section class="passage" aria-label="练习原文">
      <div class="section-head">
        <div class="source-label"><span class="section-dot"></span>原文</div>
        <select v-if="split && parts.length > 1" :value="part" aria-label="选择分段" @change="reset(Number($event.target.value))">
          <option v-for="(_, index) in parts" :key="index" :value="index">第 {{ index + 1 }} 段</option>
        </select>
        <span class="line-count">第 {{ line + 1 }} / {{ lines.length }} 句</span>
      </div>
      <p v-if="notice" role="status">{{ notice }}</p>
      <div ref="sourceBox" class="source" :class="['source-' + article.language]" :lang="languages[article.language].code">
        <span v-for="(block, i) in blocks" :key="i" class="word">
          <span v-for="group in block" :key="group.start" class="glyph"
            :class="{ 'word-space': /^\s+$/u.test(guide.chars[group.start]) }">
            <span v-if="article.language === 'ja'" class="reading">{{ group.ruby }}</span>
            <span class="glyph-text">
              <span v-for="index in group.end - group.start" :key="index" class="source-char"
                :class="characterClass(group.start + index - 1, group)">{{ guide.chars[group.start + index - 1] }}</span>
            </span>
            <span v-if="article.language === 'ko'" class="reading korean-reading">{{ group.reading }}</span>
            <span v-if="article.language !== 'en'" class="hint" aria-hidden="true">
              <template v-if="group.keys && group.keys !== ' '"><span v-for="(key, index) in group.keys" :key="index"
                class="key-letter" :class="hintClass(index, group)">{{ key }}</span></template>
            </span>
          </span>
        </span>
      </div>
      <div v-if="source.translation" class="translation"><span>译文</span><p>{{ source.translation }}</p></div>
    </section>

    <section class="entry" aria-label="输入练习">
      <div class="section-head">
        <label for="typing-input">{{ keyMode ? '按键练习' : '输入法跟打' }}</label>
        <span class="input-state" aria-live="polite">{{ complete ? (line === lines.length - 1 ? '练习完成' : '本句完成') : composing ? '正在组词' : '' }}</span>
      </div>
      <textarea id="typing-input" ref="textarea" :disabled="busy" rows="2" spellcheck="false" autocomplete="off"
        autocapitalize="off" :placeholder="keyMode ? '在这里按下提示键位' : '在这里用你的输入法跟打'"
        @beforeinput="beforeInput" @input="onInput" @keydown="handleKey" @compositionstart="compositionStart"
        @compositionupdate="compositionUpdate" @compositionend="compositionEnd" @paste.prevent></textarea>
      <div class="entry-actions">
        <div class="next-key"><span>下一键</span><kbd>{{ highlights.label }}</kbd></div>
        <div class="action-buttons">
          <button class="quiet" type="button" @click="reset(part); textarea?.focus()">重练</button>
          <button class="quiet" type="button" :disabled="line === 0 || composing" @click="move(-1)">上一句</button>
          <button class="primary small" type="button" :disabled="line >= lines.length - 1 || composing" @click="move(1)">下一句 <span aria-hidden="true">→</span></button>
        </div>
      </div>
    </section>

    <div v-if="showKeyboard" class="keyboard" aria-label="屏幕键盘">
      <div v-for="(row, index) in keyboardRows" :key="row" class="keyboard-row">
        <kbd v-for="key in row" :key="key" :class="{ highlighted: highlights.physical === key }">{{ key.toUpperCase() }}</kbd>
        <kbd v-for="key in (index === 0 ? '-=' : index === 1 ? '[]\\' : index === 2 ? &quot;;'&quot; : ',./')" :key="key"
          :class="{ highlighted: highlights.physical === key }">{{ key }}</kbd>
      </div>
      <div class="keyboard-row"><kbd class="space-key" :class="{ highlighted: highlights.physical === ' ' }">Space</kbd></div>
    </div>
  </div>
</template>
