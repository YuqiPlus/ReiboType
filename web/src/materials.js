import zh from '../../materials/zh/park-in-the-morning.json'
import en from '../../materials/en/morning-market.json'
import ja from '../../materials/ja/office-lunch.json'
import ko from '../../materials/ko/rainy-evening.json'

export const languages = {
  zh: { name: '简体中文', local: '普通话', mark: '中', keys: '拼音键位', code: 'zh-CN' },
  en: { name: '英语', local: 'English', mark: 'En', keys: '英文键位', code: 'en' },
  ja: { name: '日语', local: '日本語', mark: 'あ', keys: '罗马字键位', code: 'ja' },
  ko: { name: '韩语', local: '한국어', mark: '한', keys: '两套式键位', code: 'ko' },
}

const remoteBase = import.meta.env.VITE_MATERIAL_BASE_URL ||
  'https://raw.githubusercontent.com/YuqiPlus/ReiboType/main/materials/'
export const defaultProxy = 'https://gh-proxy.com/'
const catalogLimit = 1024 * 1024
const articleLimit = 4 * 1024 * 1024
const decoder = new TextDecoder('utf-8', { fatal: true })
let database

function openDatabase() {
  database ??= new Promise((resolve, reject) => {
    const request = indexedDB.open('ReiboType', 1)
    request.onupgradeneeded = () => request.result.createObjectStore('library')
    request.onsuccess = () => resolve(request.result)
    request.onerror = () => reject(request.error)
  })
  return database
}

async function read(key) {
  try {
    const db = await openDatabase()
    return await new Promise((resolve, reject) => {
      const request = db.transaction('library').objectStore('library').get(key)
      request.onsuccess = () => resolve(request.result)
      request.onerror = () => reject(request.error)
    })
  } catch {
    return undefined
  }
}

async function save(key, value) {
  try {
    const db = await openDatabase()
    await new Promise((resolve, reject) => {
      const tx = db.transaction('library', 'readwrite')
      tx.objectStore('library').put(value, key)
      tx.oncomplete = resolve
      tx.onabort = () => reject(tx.error)
      tx.onerror = () => reject(tx.error)
    })
    return true
  } catch {
    return false
  }
}

function requiredText(value, name) {
  if (typeof value !== 'string' || !value.trim() || /[\r\n\0]/u.test(value)) {
    throw new Error(`${name}须为一行非空文本。`)
  }
  return value.trim().normalize('NFC')
}

export function parsePack(pack) {
  const language = pack?.language
  if (!Object.hasOwn(languages, language)) throw new Error('language 请填写 zh、en、ja 或 ko。')
  const category = requiredText(pack.category, '分类')
  if (!Array.isArray(pack.items) || !pack.items.length) throw new Error('素材包中没有练习。')

  return pack.items.map((item, index) => {
    const label = `第 ${index + 1} 项`
    const title = requiredText(item?.title, `${label}的标题`)
    if (!Array.isArray(item.lines) || !item.lines.length) throw new Error(`${label}没有正文。`)
    const lines = item.lines.map((line, row) => {
      const text = requiredText(line?.text, `${label}第 ${row + 1} 行正文`).replaceAll('\t', ' ')
      const translation = line.translation ?? ''
      if (typeof translation !== 'string' || /[\r\n\0]/u.test(translation)) {
        throw new Error(`${label}第 ${row + 1} 行译文格式有误。`)
      }
      return { text, translation: translation.trim().normalize('NFC') }
    })
    return { title, category, language, lines }
  })
}

export const builtIn = [zh, en, ja, ko].map((pack, index) => ({
  ...parsePack(pack)[0],
  id: `built-in-${index}`,
  category: '日常练习',
}))

export function normalizeProxy(value) {
  if (!value.trim()) return ''
  let url
  try { url = new URL(value.trim()) } catch { throw new Error('请输入有效的 HTTPS 前缀。') }
  if (url.protocol !== 'https:' || url.username || url.password || url.search || url.hash) {
    throw new Error('请输入有效的 HTTPS 前缀。')
  }
  return url.href.replace(/\/+$/u, '') + '/'
}

async function retrieve(path, limit, proxy, parse) {
  const direct = new URL(path, new URL(remoteBase, document.baseURI)).href
  async function attempt(url, timeout) {
    const response = await fetch(url, { cache: 'no-cache', credentials: 'omit', signal: AbortSignal.timeout(timeout) })
    if (!response.ok) throw new Error(`素材服务返回 ${response.status}。`)
    if (Number(response.headers.get('content-length')) > limit) throw new Error('在线素材文件过大。')
    const bytes = await response.arrayBuffer()
    if (bytes.byteLength > limit) throw new Error('在线素材文件过大。')
    return parse(bytes)
  }
  try {
    return await attempt(direct, proxy ? 4500 : 8000)
  } catch (error) {
    if (!proxy) throw error
    return attempt(proxy + direct, 8000)
  }
}

function parseCatalog(bytes) {
  const catalog = JSON.parse(decoder.decode(bytes))
  if (catalog?.version !== 1 || !Array.isArray(catalog.items)) throw new Error('在线目录格式有误。')
  const keys = new Set()
  return catalog.items.map(entry => {
    if (!entry || !Object.hasOwn(languages, entry.language) ||
        !/^[a-z0-9](?:[a-z0-9-]{0,78}[a-z0-9])?$/u.test(entry.id) ||
        !/^[a-f0-9]{64}$/iu.test(entry.sha256)) throw new Error('在线目录项目格式有误。')
    const key = `${entry.language}/${entry.id}`
    if (keys.has(key)) throw new Error('在线目录有重复的素材。')
    keys.add(key)
    return { id: entry.id, key, language: entry.language, sha256: entry.sha256.toLowerCase(),
      title: requiredText(entry.title, '素材标题'), category: requiredText(entry.category, '素材分类') }
  })
}

export async function readCatalog() {
  return (await read('catalog')) ?? []
}

export async function refreshCatalog(proxy) {
  const result = await retrieve('index.json', catalogLimit, proxy, parseCatalog)
  await save('catalog', result)
  return result
}

export async function cachedKeys() {
  try {
    const db = await openDatabase()
    return await new Promise((resolve, reject) => {
      const request = db.transaction('library').objectStore('library').getAllKeys()
      request.onsuccess = () => resolve(request.result.filter(key => key.startsWith('article:')).map(key => key.slice(8)))
      request.onerror = () => reject(request.error)
    })
  } catch {
    return []
  }
}

export async function fetchArticle(entry, proxy) {
  const storageKey = `article:${entry.key}`
  const previous = await read(storageKey)
  if (previous?.digest === entry.sha256) return { article: previous.article, cached: true }

  try {
    const article = await retrieve(`${entry.key}.json`, articleLimit, proxy, async bytes => {
      if (globalThis.crypto?.subtle) {
        const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', bytes))
        const hex = Array.from(digest, value => value.toString(16).padStart(2, '0')).join('')
        if (hex !== entry.sha256) throw new Error('素材和目录版本不一致，请刷新目录。')
      }
      const [result, ...others] = parsePack(JSON.parse(decoder.decode(bytes)))
      if (others.length || result.title !== entry.title || result.category !== entry.category ||
          result.language !== entry.language) throw new Error('素材信息和目录不一致。')
      return { ...result, id: entry.key }
    })
    const cached = await save(storageKey, { digest: entry.sha256, article })
    return { article, cached }
  } catch (error) {
    if (previous) return { article: previous.article, cached: true }
    throw error
  }
}

export async function readImports() {
  return (await read('imports')) ?? []
}

export async function importFile(file, language) {
  if (file.size > articleLimit) throw new Error('素材文件须小于 4 MB。')
  const contents = decoder.decode(await file.arrayBuffer()).trimStart()
  const title = file.name.replace(/\.[^.]*$/u, '').trim() || '自定义练习'
  let pack
  if (/\.json$/iu.test(file.name)) {
    try { pack = JSON.parse(contents) } catch { throw new Error('素材文件的 JSON 格式有误。') }
  } else {
    pack = {
      language, category: '我的导入',
      items: [{ title, lines: contents.split(/\r\n|\r|\n/u).filter(line => line.trim()).map(text => ({ text })) }],
    }
  }
  return parsePack(pack).map((article, index) => ({
    ...article,
    id: `import-${Date.now()}-${Math.random().toString(36).slice(2)}-${index}`,
  }))
}

export function saveImports(articles) {
  return save('imports', articles)
}
