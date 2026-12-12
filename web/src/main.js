import { createApp } from 'vue'
import App from './App.vue'
import './style.css'
import icon from '../../assets/ReiboType.ico?url'

const favicon = document.createElement('link')
favicon.rel = 'icon'
favicon.href = icon
document.head.append(favicon)

createApp(App).mount('#app')

if (import.meta.env.PROD && !['macos', 'android'].includes(import.meta.env.MODE) && 'serviceWorker' in navigator) {
  navigator.serviceWorker.register(new URL('sw.js', document.baseURI)).catch(() => {})
}
