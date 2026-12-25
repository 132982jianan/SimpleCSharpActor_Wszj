<script setup lang="ts">
import { onMounted, ref } from 'vue'

interface GameTimeResp {
  systemTimeMillis: number
  gameTimeMillis: number
  offsetMillis: number
  dayKey: string
  timezone: string
}

interface NodeStatus {
  nodeKind: string
  nodeId: number
  serverType: string
  processName: string
  privateIp: string
  privateRpcPort: number
  publicIp: string
  publicPort: number
  reachable: boolean
  onlinePlayers: number
  activeMaps: number
  startInstant: number
  systemTimeMillis: number
  gameTimeMillis: number
  offsetMillis: number
  usedMemoryMb: number
  maxMemoryMb: number
  availableProcessors: number
  error: string
}

interface ReloadResult {
  nodeKind: string
  nodeId: number
  ok: boolean
  message: string
}

const apiBase = ref('')
const timeInfo = ref<GameTimeResp | null>(null)
const nodes = ref<NodeStatus[]>([])
const reloadResults = ref<ReloadResult[]>([])
const deltaHours = ref(1)
const message = ref('')
const busy = ref(false)

function url(path: string): string {
  const b = apiBase.value.trim().replace(/\/+$/, '')
  return b ? `${b}${path}` : path
}

function fmtTime(ms: number): string {
  if (!ms) return '-'
  return new Intl.DateTimeFormat('zh-CN', {
    timeZone: 'Asia/Shanghai',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
    hour12: false,
  }).format(new Date(ms))
}

async function refreshAll() {
  try {
    const [tRes, nRes] = await Promise.all([
      fetch(url('/api/game-time'), { cache: 'no-store' }),
      fetch(url('/api/nodes'), { cache: 'no-store' }),
    ])
    timeInfo.value = (await tRes.json()) as GameTimeResp
    nodes.value = (await nRes.json()) as NodeStatus[]
  } catch (err) {
    message.value = `刷新失败: ${err instanceof Error ? err.message : String(err)}`
  }
}

async function updateTime(operation: string, hours?: number) {
  busy.value = true
  message.value = ''
  try {
    const res = await fetch(url('/api/game-time/update'), {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({
        operation,
        deltaHours: hours,
      }),
    })
    const data = await res.json()
    message.value = data.message || (data.success ? '调时成功' : '调时失败')
    await refreshAll()
  } catch (err) {
    message.value = `调时请求失败: ${err instanceof Error ? err.message : String(err)}`
  } finally {
    busy.value = false
  }
}

async function resetTime() {
  busy.value = true
  message.value = ''
  try {
    const res = await fetch(url('/api/game-time/reset'), { method: 'POST' })
    const data = await res.json()
    message.value = data.message || '逻辑时钟已重置清零'
    await refreshAll()
  } catch (err) {
    message.value = `重置失败: ${err instanceof Error ? err.message : String(err)}`
  } finally {
    busy.value = false
  }
}

async function reloadConfig() {
  busy.value = true
  message.value = ''
  try {
    const res = await fetch(url('/api/config/reload'), { method: 'POST' })
    reloadResults.value = (await res.json()) as ReloadResult[]
    const okCount = reloadResults.value.filter((r) => r.ok).length
    message.value = `全集群配置热重载完成：${okCount}/${reloadResults.value.length} 节点成功`
  } catch (err) {
    message.value = `热重载失败: ${err instanceof Error ? err.message : String(err)}`
  } finally {
    busy.value = false
  }
}

onMounted(refreshAll)
</script>

<template>
  <div class="insight-root">
    <header class="header">
      <div>
        <h1>SimpleCSharpActor · MMO Insight 运维面板</h1>
        <p>分布式逻辑时钟推进与重置 · 4-Node 同构集群巡检 · Luban 策划表全服热重载</p>
      </div>
      <div class="header-actions">
        <input v-model="apiBase" placeholder="Insight 地址（留空走代理 /api）" />
        <button class="btn" @click="refreshAll">刷新状态</button>
      </div>
    </header>

    <div v-if="message" class="banner">{{ message }}</div>

    <section class="card">
      <h2>分布式逻辑时钟（Asia/Shanghai）</h2>
      <div v-if="timeInfo" class="time-grid">
        <div class="metric">
          <span>逻辑时间</span>
          <strong>{{ fmtTime(timeInfo.gameTimeMillis) }}</strong>
        </div>
        <div class="metric">
          <span>物理时间</span>
          <strong>{{ fmtTime(timeInfo.systemTimeMillis) }}</strong>
        </div>
        <div class="metric">
          <span>当前逻辑日</span>
          <strong>{{ timeInfo.dayKey }}</strong>
        </div>
        <div class="metric">
          <span>累计偏移</span>
          <strong>{{ Math.round(timeInfo.offsetMillis / 3600000) }} 小时 ({{ timeInfo.offsetMillis }} ms)</strong>
        </div>
      </div>

      <div class="controls">
        <input v-model.number="deltaHours" type="number" min="1" max="720" style="width: 90px" />
        <button class="btn primary" :disabled="busy" @click="updateTime('ADD_HOURS', deltaHours)">快进 N 小时</button>
        <button class="btn" :disabled="busy" @click="updateTime('NEXT_DAY')">跳至次日零点</button>
        <button class="btn" :disabled="busy" @click="updateTime('NEXT_WEEK')">跳至下周一零点</button>
        <button class="btn danger" :disabled="busy" @click="resetTime()">清零重置逻辑时钟</button>
      </div>
    </section>

    <section class="card">
      <div class="card-head">
        <h2>全集群节点巡检（{{ nodes.length }} 节点）</h2>
        <button class="btn primary" :disabled="busy" @click="reloadConfig()">全集群 Luban 配置热重载</button>
      </div>
      <table>
        <thead>
          <tr>
            <th>进程名</th>
            <th>类型/ID</th>
            <th>在线/地图</th>
            <th>内网 gRPC</th>
            <th>对外端口</th>
            <th>可达</th>
            <th>内存 (Used/Max MB)</th>
            <th>CPU 核</th>
            <th>节点逻辑时间</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="n in nodes" :key="n.processName">
            <td><strong>{{ n.processName }}</strong></td>
            <td>{{ n.nodeKind }}#{{ n.nodeId }} {{ n.serverType ? `(${n.serverType})` : '' }}</td>
            <td>{{ n.onlinePlayers ?? 0 }} / {{ n.activeMaps ?? 0 }}</td>
            <td>{{ n.privateIp }}:{{ n.privateRpcPort }}</td>
            <td>{{ n.publicPort > 0 ? `${n.publicIp}:${n.publicPort}` : '-' }}</td>
            <td>
              <span :class="n.reachable ? 'ok' : 'err'">{{ n.reachable ? '在线' : n.error || '不可达' }}</span>
            </td>
            <td>{{ n.usedMemoryMb }} / {{ n.maxMemoryMb }} MB</td>
            <td>{{ n.availableProcessors }}</td>
            <td>{{ fmtTime(n.gameTimeMillis) }}</td>
          </tr>
        </tbody>
      </table>

      <div v-if="reloadResults.length > 0" class="reload-list">
        <h3>最近一次配置热重载明细</h3>
        <div v-for="r in reloadResults" :key="r.nodeKind + r.nodeId" class="reload-row">
          <span>{{ r.nodeKind }}#{{ r.nodeId }}</span>
          <span :class="r.ok ? 'ok' : 'err'">{{ r.ok ? '成功' : '失败' }} — {{ r.message }}</span>
        </div>
      </div>
    </section>
  </div>
</template>

<style>
* { box-sizing: border-box; }
body { margin: 0; font-family: 'PingFang SC', 'Microsoft YaHei', sans-serif; background: #0f172a; color: #f1f5f9; }
.insight-root { max-width: 1120px; margin: 0 auto; padding: 24px; display: flex; flex-direction: column; gap: 20px; }
.header { display: flex; justify-content: space-between; align-items: center; flex-wrap: wrap; gap: 12px; }
.header h1 { margin: 0; font-size: 24px; color: #38bdf8; }
.header p { margin: 4px 0 0; color: #94a3b8; font-size: 13px; }
.header-actions { display: flex; gap: 8px; }
input { padding: 8px 12px; border-radius: 8px; border: 1px solid #334155; background: #1e293b; color: #f8fafc; }
.btn { padding: 8px 14px; border-radius: 8px; border: none; background: #334155; color: #f8fafc; cursor: pointer; font-weight: 600; }
.btn.primary { background: #0284c7; }
.btn.danger { background: #dc2626; }
.btn:disabled { opacity: 0.45; cursor: not-allowed; }
.banner { padding: 12px 16px; border-radius: 10px; background: #1e3a5f; border: 1px solid #38bdf8; }
.card { background: #1e293b; border: 1px solid #334155; border-radius: 14px; padding: 20px; }
.card h2 { margin: 0 0 14px; font-size: 18px; }
.card-head { display: flex; justify-content: space-between; align-items: center; margin-bottom: 14px; }
.time-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 12px; margin-bottom: 16px; }
.metric { padding: 12px; border-radius: 10px; background: #0f172a; display: flex; flex-direction: column; gap: 4px; }
.metric span { font-size: 12px; color: #94a3b8; }
.metric strong { font-size: 15px; color: #f8fafc; }
.controls { display: flex; gap: 10px; flex-wrap: wrap; align-items: center; }
table { width: 100%; border-collapse: collapse; font-size: 13px; }
th, td { padding: 10px 8px; border-bottom: 1px solid #334155; text-align: left; }
.ok { color: #34d399; font-weight: 600; }
.err { color: #f87171; font-weight: 600; }
.reload-list { margin-top: 16px; padding-top: 12px; border-top: 1px solid #334155; }
.reload-row { display: flex; justify-content: space-between; padding: 6px 0; font-size: 13px; }
</style>
