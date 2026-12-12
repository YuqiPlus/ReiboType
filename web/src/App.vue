<script setup>
import { computed, nextTick, onMounted, onUnmounted, ref, shallowRef, watch } from 'vue'
import PracticePanel from './PracticePanel.vue'
import {
  builtIn, cachedKeys, defaultProxy, fetchArticle, importFile, languages, normalizeProxy, readCatalog,
  readImports, refreshCatalog, saveImports,
} from './materials.js'
import logo from '../../assets/ReiboType.ico?url'
import template from '../../material-template.json?url'
import pinyinLicense from '../../assets/Pinyin.LICENSE.txt?url'
import japaneseLicense from '../../assets/JapaneseReadings.LICENSE.txt?url'

function preferences() {
  try { return JSON.parse(localStorage.getItem('reibotype-preferences')) ?? {} } catch { return {} }
}

const saved = preferences()
const language = ref(Object.hasOwn(languages, saved.language) ? saved.language : 'zh')
const mode = ref(saved.mode === 'keys' ? 'keys' : 'ime')
const split = ref(saved.split === true)
const showKeyboard = ref(saved.showKeyboard === true)
const proxy = ref(typeof saved.proxy === 'string' ? saved.proxy : defaultProxy)
const proxyText = ref('')
const scope = ref('all')
const category = ref('')
const query = ref('')
const article = shallowRef(null)
const imports = shallowRef([])
const catalog = shallowRef([])
const downloaded = shallowRef(new Set())
const pending = ref('')
const status = ref('')
const refreshing = ref(false)
const fileInput = ref(null)
const proxyDialog = ref(null)
const proxyError = ref('')
const licenses = ref(null)
let navigation = 0
let articleScroll = 0
let categoryScroll = 0

watch([language, mode, split, showKeyboard, proxy], () => {
  try {
    localStorage.setItem('reibotype-preferences', JSON.stringify({
      language: language.value, mode: mode.value, split: split.value, showKeyboard: showKeyboard.value, proxy: proxy.value,
    }))
  } catch { /* The current session can still use its settings. */ }
})

const languageInfo = computed(() => languages[language.value])
const local = computed(() => [...builtIn, ...imports.value].filter(item => item.language === language.value))
const online = computed(() => catalog.value.filter(item => item.language === language.value))
const visibleEntries = computed(() => scope.value === 'local' ? local.value : scope.value === 'online' ? online.value :
  [...local.value, ...online.value])
const groups = computed(() => {
  const classified = new Map()
  for (const item of visibleEntries.value) {
    if (!classified.has(item.category)) classified.set(item.category, [])
    classified.get(item.category).push(item)
  }
  return [...classified].map(([name, entries]) => ({ name, entries }))
})
const matching = computed(() => {
  const value = query.value.trim().toLowerCase()
  const entries = category.value ? (groups.value.find(group => group.name === category.value)?.entries ?? []) :
    visibleEntries.value
  return value ? entries.filter(item => (item.title + ' ' + item.category).toLowerCase().includes(value)) : entries
})
const demo = computed(() => builtIn.find(item => item.language === language.value))

function jumpTop() {
  window.scrollTo(0, 0)
}

function clearPending() {
  navigation++
  pending.value = ''
  status.value = ''
}

function chooseLanguage(code) {
  clearPending()
  language.value = code
  category.value = ''
  query.value = ''
  article.value = null
  jumpTop()
}

function chooseScope(value) {
  clearPending()
  scope.value = value
  category.value = ''
  query.value = ''
}

function openCategory(value) {
  clearPending()
  categoryScroll = window.scrollY
  category.value = value
  query.value = ''
  jumpTop()
}

function backToLibrary() {
  clearPending()
  const position = article.value ? articleScroll : categoryScroll
  if (article.value) {
    article.value = null
  } else {
    category.value = ''
    query.value = ''
  }
  nextTick(() => window.scrollTo(0, position))
}

function androidBack() {
  if (proxyDialog.value?.open) proxyDialog.value.close()
  else if (article.value) backToLibrary()
  else if (licenses.value?.open) licenses.value.open = false
  else if (pending.value) clearPending()
  else if (query.value) query.value = ''
  else if (category.value) backToLibrary()
  else if (scope.value !== 'all') {
    chooseScope('all')
    jumpTop()
  } else return false
  return true
}

async function updateCatalog(showConfirmation = false) {
  if (refreshing.value) return
  if (!article.value && !pending.value) status.value = ''
  refreshing.value = true
  try {
    catalog.value = await refreshCatalog(proxy.value)
    if (showConfirmation && !pending.value) status.value = '在线目录已刷新。'
  } catch {
    if (!pending.value) status.value = catalog.value.length ? '暂时无法刷新目录，已下载的素材仍可练习。' :
      '暂时连不上在线素材库。可使用本地练习，或调整备用地址后再刷新。'
  } finally {
    refreshing.value = false
  }
}

onMounted(async () => {
  if (import.meta.env.MODE === 'android') window.reiboTypeBack = androidBack
  const [loadedCatalog, loadedImports, keys] = await Promise.all([readCatalog(), readImports(), cachedKeys()])
  catalog.value = loadedCatalog
  imports.value = loadedImports
  downloaded.value = new Set(keys)
  if (!loadedCatalog.length) await updateCatalog()
})
onUnmounted(() => {
  if (window.reiboTypeBack === androidBack) delete window.reiboTypeBack
})

async function openEntry(item) {
  clearPending()
  articleScroll = window.scrollY
  const request = navigation
  if (item.lines) {
    article.value = item
    jumpTop()
    return
  }
  pending.value = item.key
  try {
    const result = await fetchArticle(item, proxy.value)
    if (result.cached) downloaded.value = new Set([...downloaded.value, item.key])
    if (request !== navigation) return
    article.value = result.article
    if (!result.cached) status.value = '浏览器无法保存缓存，下次打开这篇素材需要联网。'
    jumpTop()
  } catch {
    if (request === navigation) status.value = '暂时无法打开这篇素材，请检查网络或刷新目录。'
  } finally {
    if (request === navigation) pending.value = ''
  }
}

async function onImport(event) {
  const file = event.target.files?.[0]
  event.target.value = ''
  if (!file) return
  try {
    const items = await importFile(file, language.value)
    const all = [...imports.value, ...items]
    imports.value = all
    const keep = await saveImports(all)
    chooseLanguage(items[0].language)
    scope.value = 'local'
    category.value = items[0].category
    status.value = keep ? `已导入 ${items.length} 篇素材。` : '已导入本次会话。浏览器无法保存，关闭后需重新导入。'
  } catch (error) {
    status.value = error.message || '无法导入这个文件。'
  }
}

function configureProxy() {
  proxyText.value = proxy.value
  proxyError.value = ''
  proxyDialog.value?.showModal()
}

function saveProxy() {
  try {
    proxy.value = normalizeProxy(proxyText.value)
    proxyDialog.value?.close()
    status.value = proxy.value ? '备用地址已保存。' : '备用地址已关闭。'
  } catch (error) { proxyError.value = error.message }
}
</script>

<template>
  <div class="layout" :class="{ 'practicing': article }">
    <aside class="sidebar">
      <button class="brand" type="button" aria-label="ReiboType 素材库" @click="chooseLanguage(language)">
        <img :src="logo" width="40" height="40" alt="">
        <span>ReiboType<span class="brand-sub">多语言打字练习</span></span>
      </button>
      <nav class="language-menu" aria-label="练习语言">
        <p>练习语言</p>
        <button v-for="(item, code) in languages" :key="code" type="button"
          :aria-current="language === code ? 'true' : undefined" @click="chooseLanguage(code)">
          <span class="language-icon" aria-hidden="true">{{ item.mark }}</span>
          <span class="language-names">{{ item.name }}<small>{{ item.local }}</small></span>
        </button>
      </nav>
      <div class="sidebar-bottom">
        <a :href="template" download="material-template.json">素材导入模板 <span aria-hidden="true">↓</span></a>
        <details ref="licenses">
          <summary>词表许可</summary>
          <a :href="pinyinLicense" target="_blank" rel="noopener">拼音词表</a>
          <a :href="japaneseLicense" target="_blank" rel="noopener">日语词表</a>
        </details>
      </div>
    </aside>

    <main class="workspace">
      <header class="topbar">
        <ol class="breadcrumbs" aria-label="当前位置">
          <li><button type="button" @click="chooseLanguage(language)">素材库</button></li>
          <li>{{ languageInfo.name }}</li>
          <li v-if="category && !article">{{ category }}</li>
          <li v-if="article">练习</li>
        </ol>
        <input ref="fileInput" hidden type="file" accept=".txt,.json,text/plain,application/json" @change="onImport">
        <button class="secondary import-button" type="button" @click="fileInput?.click()"><span aria-hidden="true">＋</span> 导入素材</button>
      </header>

      <div class="content">
        <p v-if="status && article" class="notice" role="status">{{ status }}</p>
        <template v-if="article">
          <button class="back" type="button" @click="backToLibrary"><span aria-hidden="true">←</span> 返回素材</button>
          <PracticePanel :key="article.id" :article="article" v-model:mode="mode" v-model:split="split"
            v-model:show-keyboard="showKeyboard" />
        </template>
        <template v-else>
          <section v-if="!category && scope === 'all' && !query.trim()" class="hero" aria-label="快速开始">
            <div class="hero-content">
              <span class="hero-kicker"><span></span> 快速开始</span>
              <h1>{{ languageInfo.name }}打字练习</h1>
              <p>《{{ demo.title }}》 · {{ demo.lines.length }} 句</p>
              <button class="primary" type="button" @click="openEntry(demo)">开始练习 <span aria-hidden="true">→</span></button>
            </div>
            <div class="hero-keys" aria-hidden="true"><span>R</span><span>E</span><span>I</span></div>
          </section>
          <section class="library" aria-label="练习素材">
            <button v-if="category" class="back" type="button" @click="backToLibrary"><span aria-hidden="true">←</span> 返回分类</button>
            <header class="library-title">
              <div>
                <h1 v-if="category || scope !== 'all' || query.trim()">{{ category || '练习素材' }}</h1>
                <h2 v-else>练习素材</h2>
                <p v-if="category">{{ matching.length }} 篇素材</p>
                <p v-else class="library-description">按语言和分类浏览，点开一篇开始跟打。</p>
              </div>
              <div class="library-actions">
                <button class="secondary" type="button" :disabled="refreshing" @click="updateCatalog(true)">
                  <span aria-hidden="true">↻</span> {{ refreshing ? '读取中' : '刷新目录' }}
                </button>
                <button class="icon-button" type="button" @click="configureProxy" aria-label="备用地址" title="备用地址">⚙</button>
              </div>
            </header>
            <div class="library-controls">
              <div class="tabs" aria-label="素材来源">
                <button v-for="[code, name] in [['all','全部素材'], ['local','本地素材'], ['online','在线素材库']]"
                  :key="code" type="button" :aria-pressed="scope === code" @click="chooseScope(code)">{{ name }}</button>
              </div>
              <label class="search"><span aria-hidden="true">⌕</span><input v-model="query" type="search" aria-label="搜索素材" placeholder="搜索素材"></label>
            </div>
            <p v-if="status" class="notice" role="status">{{ status }}</p>
            <div v-if="category || query.trim()" class="materials">
              <button v-for="item in matching" :key="item.key ?? item.id" class="material-row" type="button"
                :disabled="pending === item.key && Boolean(item.key)" @click="openEntry(item)">
                <span class="material-icon" aria-hidden="true">≡</span>
                <span class="row-name">{{ item.title }}<small v-if="!category">{{ item.category }}</small></span>
                <span class="row-status">{{ item.key ? (pending === item.key ? '打开中…' : downloaded.has(item.key) ? '已下载' : '下载并练习') : '开始练习' }}</span>
                <span class="row-arrow" aria-hidden="true">›</span>
              </button>
              <p v-if="!matching.length" class="empty">没有找到符合条件的素材。</p>
            </div>
            <div v-else class="materials">
              <button v-for="group in groups" :key="group.name" class="material-row" type="button" @click="openCategory(group.name)">
                <span class="material-icon" aria-hidden="true">{{ group.entries.some(item => item.key) ? '☁' : '≡' }}</span>
                <span class="row-name">{{ group.name }}<small>{{ group.entries.length }} 篇素材</small></span>
                <span class="row-arrow" aria-hidden="true">›</span>
              </button>
              <p v-if="!groups.length" class="empty">{{ refreshing ? '正在读取在线目录…' : '当前没有可显示的素材。' }}</p>
            </div>
          </section>
        </template>
      </div>
    </main>

    <dialog ref="proxyDialog" class="proxy-dialog" @close="proxyError = ''">
      <form @submit.prevent="saveProxy">
        <h2>在线素材备用地址</h2>
        <label for="proxy-prefix">HTTPS 前缀</label>
        <input id="proxy-prefix" v-model="proxyText" type="text" inputmode="url" spellcheck="false" placeholder="https://gh-proxy.com/">
        <p>GitHub 连接失败时重试。留空可关闭。</p>
        <p v-if="proxyError" class="form-error" role="alert">{{ proxyError }}</p>
        <div class="dialog-actions">
          <button type="button" class="quiet" @click="proxyText = defaultProxy">恢复默认</button>
          <button type="button" class="secondary" @click="proxyDialog?.close()">取消</button>
          <button type="submit" class="primary small">保存</button>
        </div>
      </form>
    </dialog>
  </div>
</template>
