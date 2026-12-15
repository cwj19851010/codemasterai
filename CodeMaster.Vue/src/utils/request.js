import axios from 'axios'
import { ElMessage } from 'element-plus'
import router from '@/router'
import i18n from '@/i18n'
import { getToken } from '@/utils/auth'
import {
  DEFAULT_CODEMASTER_SERVER_BASE_URL,
  getCodeMasterClientConfig,
  isCodeMasterClient,
  normalizeCodeMasterServerBaseUrl
} from '@/utils/codegenExecution'

const t = (key, params) => i18n.global.t(key, params)

// 登录过期时，401 拦截器已经弹了「登录已过期」，但页面里的 catch 往往还会再弹一条
// 「查询失败 / 加载失败」，同一个失效请求最终出现两条提示。这里在认证失效提示后的
// 短时间内吞掉后续的 error 提示，并保证并发的多个 401 只提示一次。
const AUTH_EXPIRED_TOAST_SUPPRESS_MS = 2000
const AUTH_EXPIRED_TOAST_INTERVAL_MS = 3000

let rawErrorToast = null
let errorToastPatched = false
let suppressErrorToastUntil = 0
let lastLoginExpiredToastAt = 0

function patchErrorToast() {
  if (errorToastPatched) return
  errorToastPatched = true
  rawErrorToast = ElMessage.error
  ElMessage.error = (options, appContext) => {
    if (Date.now() < suppressErrorToastUntil) {
      return undefined
    }
    return rawErrorToast(options, appContext)
  }
}

function showLoginExpiredToast() {
  patchErrorToast()
  const now = Date.now()
  suppressErrorToastUntil = now + AUTH_EXPIRED_TOAST_SUPPRESS_MS
  if (now - lastLoginExpiredToastAt < AUTH_EXPIRED_TOAST_INTERVAL_MS) {
    return
  }
  lastLoginExpiredToastAt = now
  // 走未被包装的原始方法，避免被上面的抑制窗口吞掉
  rawErrorToast(t('login_expired'))
}

async function resetAuthState() {
  // 清除 Pinia 持久化的数据
  localStorage.removeItem('user')
  localStorage.removeItem('permission')
  try {
    // 动态导入避免 request ↔ store 的循环依赖
    const [{ useUserStore }, { usePermissionStore }] = await Promise.all([
      import('@/stores/user'),
      import('@/stores/permission')
    ])
    const userStore = useUserStore()
    // 只重置内存状态，不调用 logout()，否则会再次请求 /auth/logout 触发 401 循环
    userStore.token = ''
    userStore.userInfo = null
    userStore.roles = []
    userStore.permissions = []
    usePermissionStore().clearRoutes()
  } catch (e) {
    console.error('重置登录状态失败:', e)
  }
  if (router.currentRoute.value.path !== '/login') {
    router.push('/login')
  }
}

function getServerBaseUrl() {
  if (!isCodeMasterClient()) {
    return ''
  }

  const config = {
    ...getCodeMasterClientConfig(),
    ...(window.__CODEMASTER_CLIENT__ || {})
  }

  if (config.serverBaseUrl) {
    return normalizeCodeMasterServerBaseUrl(config.serverBaseUrl)
  }

  return normalizeCodeMasterServerBaseUrl(DEFAULT_CODEMASTER_SERVER_BASE_URL)
}

function getApiBaseUrl() {
  const serverBaseUrl = getServerBaseUrl()
  return serverBaseUrl ? `${serverBaseUrl}/api` : '/api'
}

function normalizeApiUrl(config) {
  if (typeof config.url !== 'string' || /^https?:\/\//i.test(config.url)) {
    return
  }

  if (config.url.startsWith('/api/')) {
    config.url = config.url.slice(4)
  }
}

function normalizeDateValues(value) {
  if (value instanceof Date) {
    return value.toISOString()
  }

  if (Array.isArray(value)) {
    return value.map(item => normalizeDateValues(item))
  }

  if (value && typeof value === 'object') {
    Object.keys(value).forEach(key => {
      value[key] = normalizeDateValues(value[key])
    })
  }

  return value
}

function isAnonymousApi(url) {
  if (typeof url !== 'string') {
    return false
  }

  const normalized = url.replace(/^\/api/i, '').toLowerCase()
  return normalized === '/auth/login' ||
    normalized.startsWith('/account/')
}

const service = axios.create({
  baseURL: '/api',
  timeout: 10000
})

// 请求拦截器
service.interceptors.request.use(
  config => {
    const serverBaseUrl = getServerBaseUrl()
    if (isCodeMasterClient() && !serverBaseUrl && typeof config.url === 'string' && !/^https?:\/\//i.test(config.url)) {
      return Promise.reject(new Error('请先填写服务器地址'))
    }

    config.baseURL = getApiBaseUrl()
    normalizeApiUrl(config)
    normalizeDateValues(config.params)
    normalizeDateValues(config.data)

    const skipAuth = isAnonymousApi(config.url)

    // 从 Pinia 持久化存储中读取 token
    const userStore = localStorage.getItem('user')
    if (!skipAuth && userStore) {
      try {
        const user = JSON.parse(userStore)
        if (user.token) {
          config.headers['Authorization'] = `Bearer ${user.token}`
        }
      } catch (e) {
        console.error('解析 user store 失败:', e)
      }
    }

    // 从 settings store 中读取语言设置
    if (!skipAuth && !config.headers['Authorization']) {
      const token = getToken()
      if (token) {
        config.headers['Authorization'] = `Bearer ${token}`
      }
    }

    if (skipAuth) {
      delete config.headers.Authorization
      delete config.headers.authorization
    }

    const settingsStore = localStorage.getItem('settings')
    if (settingsStore) {
      try {
        const settings = JSON.parse(settingsStore)
        if (settings.language) {
          config.headers['Accept-Language'] = settings.language
        }
      } catch (e) {
        console.error('解析 settings store 失败:', e)
      }
    }
    return config
  },
  error => {
    console.error('请求错误:', error)
    return Promise.reject(error)
  }
)

// 响应拦截器
service.interceptors.response.use(
  response => {
    const res = response.data

    // 如果返回的是标准 ApiResponse 格式 { code, message, data }
    // 注意：code 必须是数字类型，避免与业务数据中的 code 字段混淆
    if (res && typeof res === 'object' && !Array.isArray(res) && typeof res.code === 'number') {
      // 检查业务状态码
      if (res.code === 200) {
        // 返回 data 字段（自动解包）
        return res.data
      } else {
        // 业务错误
        ElMessage.error(res.message || t('request_failed'))
        return Promise.reject(new Error(res.message || t('request_failed')))
      }
    }

    // 如果不是标准格式，直接返回（数组、字典、分页对象等）
    return res
  },
  error => {
    console.error('响应错误:', error)

    // axios 在超时后会 abort 自己的等待，但服务端请求仍在继续执行。只有长耗时接口
    // （变更集应用 / 代码生成 / 构建）才值得提示"转后台"，短接口超时说明是真有问题。
    const isTimeout = error.code === 'ECONNABORTED' ||
      error.code === 'ETIMEDOUT' ||
      /timeout of \d+ms exceeded/i.test(String(error.message || ''))
    const isLongRunningTimeout = isTimeout && Number(error.config?.timeout || 0) >= 120000

    // 处理 401 未授权
    if (error.response && error.response.status === 401) {
      showLoginExpiredToast()
      // 不等待：先让请求按原样 reject，避免拖慢调用方的失败回调
      resetAuthState()
    } else if (isLongRunningTimeout) {
      // 直接把 axios 原文 "timeout of 180000ms exceeded" 抛给用户既不可读，
      // 又会把一次正常的长时间任务误导成失败；真正的结果由调用方轮询服务端状态得到。
      ElMessage.warning('请求耗时较长，已切换为后台继续执行；结果会自动同步，请稍候刷新')
    } else {
      // 只在有错误消息时才显示，避免显示 undefined
      const errorMsg = error.response?.data?.message || error.message
      if (errorMsg) {
        ElMessage.error(errorMsg)
      }
    }

    return Promise.reject(error)
  }
)

export default service
