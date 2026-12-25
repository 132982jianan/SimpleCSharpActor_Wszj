/**
 * 从 protobuf/client/*.proto 自动生成 Unity HybridCLR + protobuf-net v3 协议代码：
 * 1. ProtoModels.cs     : 全部 enum 与 [ProtoContract]/[ProtoMember] 强类型消息类（proto3 默认值 + packed 兼容）
 * 2. ProtoMsgRegistry.cs: 编译期 MsgId <-> Type 双向路由映射表，消除业务层消息号与类型名硬编码
 */
import fs from 'node:fs'
import path from 'node:path'

const [protoDir, outDir] = process.argv.slice(2)
if (!protoDir || !outDir) {
  console.error('Usage: node gen_csharp_protobuf_net.mjs <proto_client_dir> <out_cs_dir>')
  process.exit(1)
}

const files = fs
  .readdirSync(protoDir)
  .filter((f) => f.endsWith('.proto'))
  .sort()

/** @type {{ name: string, source: string, comment: string, entries: { key: string, value: number, comment: string }[] }[]} */
const enums = []
/** @type {Set<string>} */
const enumNames = new Set()
/** @type {{ name: string, source: string, comment: string, fields: { repeated: boolean, protoType: string, name: string, tag: number, comment: string }[] }[]} */
const messages = []

function toPascalCase(rawName) {
  if (!rawName) return rawName
  return rawName
    .split('_')
    .filter(Boolean)
    .map((part) => part.charAt(0).toUpperCase() + part.slice(1))
    .join('')
}

function escapeXmlComment(text) {
  return (text || '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
}

const SCALAR_TYPE_MAP = {
  int32: { csType: 'int', packed: true, dataFormat: null, defaultExpr: null },
  int64: { csType: 'long', packed: true, dataFormat: null, defaultExpr: null },
  uint32: { csType: 'uint', packed: true, dataFormat: null, defaultExpr: null },
  uint64: { csType: 'ulong', packed: true, dataFormat: null, defaultExpr: null },
  sint32: { csType: 'int', packed: true, dataFormat: 'DataFormat.ZigZag', defaultExpr: null },
  sint64: { csType: 'long', packed: true, dataFormat: 'DataFormat.ZigZag', defaultExpr: null },
  fixed32: { csType: 'uint', packed: true, dataFormat: 'DataFormat.FixedSize', defaultExpr: null },
  fixed64: { csType: 'ulong', packed: true, dataFormat: 'DataFormat.FixedSize', defaultExpr: null },
  sfixed32: { csType: 'int', packed: true, dataFormat: 'DataFormat.FixedSize', defaultExpr: null },
  sfixed64: { csType: 'long', packed: true, dataFormat: 'DataFormat.FixedSize', defaultExpr: null },
  bool: { csType: 'bool', packed: true, dataFormat: null, defaultExpr: null },
  float: { csType: 'float', packed: true, dataFormat: null, defaultExpr: null },
  double: { csType: 'double', packed: true, dataFormat: null, defaultExpr: null },
  string: { csType: 'string', packed: false, dataFormat: null, defaultExpr: 'string.Empty' },
  bytes: { csType: 'byte[]', packed: false, dataFormat: null, defaultExpr: 'Array.Empty<byte>()' },
}

for (const file of files) {
  const fullPath = path.join(protoDir, file)
  const raw = fs.readFileSync(fullPath, 'utf8')
  const rawLines = raw.split(/\r?\n/)

  let i = 0
  while (i < rawLines.length) {
    const line = rawLines[i].trim()
    const enumStart = /^enum\s+([A-Za-z_][A-Za-z0-9_]*)\s*\{/.exec(line)
    if (enumStart) {
      const enumName = enumStart[1]
      const prevComment =
        i > 0 && rawLines[i - 1].trim().startsWith('//')
          ? rawLines[i - 1].trim().replace(/^\/\/+\s*/, '')
          : ''
      const entries = []
      i++
      while (i < rawLines.length) {
        const cur = rawLines[i].trim()
        if (cur.startsWith('}')) {
          i++
          break
        }
        if (cur && !cur.startsWith('//') && !cur.startsWith('option ')) {
          const itemMatch = /^([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(-?\d+)\s*;(?:\s*\/\/\s*(.*))?$/.exec(cur)
          if (itemMatch) {
            entries.push({
              key: itemMatch[1],
              value: Number(itemMatch[2]),
              comment: (itemMatch[3] || '').trim(),
            })
          }
        }
        i++
      }
      enums.push({ name: enumName, source: file, comment: prevComment, entries })
      enumNames.add(enumName)
      continue
    }

    const msgStart = /^message\s+([A-Za-z_][A-Za-z0-9_]*)\s*\{/.exec(line)
    if (msgStart) {
      const msgName = msgStart[1]
      const prevComment =
        i > 0 && rawLines[i - 1].trim().startsWith('//')
          ? rawLines[i - 1].trim().replace(/^\/\/+\s*/, '')
          : ''
      const fields = []
      if (line.includes('}')) {
        messages.push({ name: msgName, source: file, comment: prevComment, fields })
        i++
        continue
      }
      i++
      while (i < rawLines.length) {
        const cur = rawLines[i].trim()
        if (cur.startsWith('}')) {
          i++
          break
        }
        if (cur && !cur.startsWith('//') && !cur.startsWith('option ')) {
          const fieldMatch =
            /^(?:(repeated|optional)\s+)?([A-Za-z_][A-Za-z0-9_.]*)\s+([A-Za-z_][A-Za-z0-9_]*)\s*=\s*(\d+)\s*(?:\[[^\]]*\])?\s*;(?:\s*\/\/\s*(.*))?$/.exec(
              cur,
            )
          if (fieldMatch) {
            fields.push({
              repeated: fieldMatch[1] === 'repeated',
              protoType: fieldMatch[2],
              name: fieldMatch[3],
              tag: Number(fieldMatch[4]),
              comment: (fieldMatch[5] || '').trim(),
            })
          }
        }
        i++
      }
      messages.push({ name: msgName, source: file, comment: prevComment, fields })
      continue
    }

    i++
  }
}

const msgIdEnum = enums.find((e) => e.name === 'MsgId')
if (!msgIdEnum) {
  console.error('[protobuf] 未在 protobuf/client/*.proto 中找到 enum MsgId')
  process.exit(1)
}

const messageSet = new Set(messages.map((m) => m.name))
const msgTypeMappings = []
for (const item of msgIdEnum.entries) {
  if (item.value === 0) continue
  const stripped = item.key.startsWith('Msg') ? item.key.slice(3) : item.key
  if (!messageSet.has(stripped)) {
    console.error(`[protobuf] MsgId.${item.key} 无法自动匹配到 message ${stripped}`)
    process.exit(1)
  }
  msgTypeMappings.push({
    key: item.key,
    value: item.value,
    typeName: stripped,
  })
}

// ==================== 1. 生成 ProtoModels.cs ====================
const modelLines = [
  '// <auto-generated>',
  '// 由 protobuf/导出协议.bat 自动生成的 protobuf-net v3 强类型协议模型（请勿手动修改）。',
  '// </auto-generated>',
  'using System;',
  'using System.Collections.Generic;',
  'using ProtoBuf;',
  '',
  'namespace SimpleRustActor.HotUpdate.Proto',
  '{',
]

for (const e of enums) {
  if (e.comment) {
    modelLines.push(`    /// <summary>${escapeXmlComment(e.comment)}（来源：${e.source}）</summary>`)
  } else {
    modelLines.push(`    /// <summary>来源：${e.source}</summary>`)
  }
  modelLines.push('    [ProtoContract]')
  modelLines.push(`    public enum ${e.name}`)
  modelLines.push('    {')
  for (const item of e.entries) {
    if (item.comment) {
      modelLines.push(`        /// <summary>${escapeXmlComment(item.comment)}</summary>`)
    }
    modelLines.push(`        [ProtoEnum]`)
    modelLines.push(`        ${item.key} = ${item.value},`)
  }
  modelLines.push('    }')
  modelLines.push('')
}

for (const m of messages) {
  if (m.comment) {
    modelLines.push(`    /// <summary>${escapeXmlComment(m.comment)}（来源：${m.source}）</summary>`)
  } else {
    modelLines.push(`    /// <summary>来源：${m.source}</summary>`)
  }
  modelLines.push('    [ProtoContract]')
  modelLines.push(`    public sealed partial class ${m.name}`)
  modelLines.push('    {')
  for (const f of m.fields) {
    const propName = toPascalCase(f.name)
    const scalar = SCALAR_TYPE_MAP[f.protoType]
    const isEnum = enumNames.has(f.protoType)
    const elemCsType = scalar ? scalar.csType : f.protoType
    const attrParts = [String(f.tag)]

    if (scalar && scalar.dataFormat) {
      attrParts.push(`DataFormat = ${scalar.dataFormat}`)
    }
    if (f.repeated && ((scalar && scalar.packed) || isEnum)) {
      attrParts.push('IsPacked = true')
    }

    if (f.comment) {
      modelLines.push(`        /// <summary>${escapeXmlComment(f.comment)}</summary>`)
    }
    modelLines.push(`        [ProtoMember(${attrParts.join(', ')})]`)

    if (f.repeated) {
      modelLines.push(`        public List<${elemCsType}> ${propName} { get; set; } = new List<${elemCsType}>();`)
    } else if (scalar && scalar.defaultExpr) {
      modelLines.push(`        public ${elemCsType} ${propName} { get; set; } = ${scalar.defaultExpr};`)
    } else {
      modelLines.push(`        public ${elemCsType} ${propName} { get; set; }`)
    }
    modelLines.push('')
  }
  modelLines.push('    }')
  modelLines.push('')
}

modelLines.push('}')
modelLines.push('')

// ==================== 2. 生成 ProtoMsgRegistry.cs ====================
const registryLines = [
  '// <auto-generated>',
  '// 由 protobuf/导出协议.bat 自动生成的 MsgId <-> Type 双向路由映射表（请勿手动修改）。',
  '// </auto-generated>',
  'using System;',
  'using System.Collections.Generic;',
  '',
  'namespace SimpleRustActor.HotUpdate.Proto',
  '{',
  '    /// <summary>客户端协议 MsgId 与强类型消息实体双向注册表</summary>',
  '    public static class ProtoMsgRegistry',
  '    {',
  '        private static readonly Dictionary<MsgId, Type> IdToType = new Dictionary<MsgId, Type>',
  '        {',
]

for (const m of msgTypeMappings) {
  registryLines.push(`            { MsgId.${m.key}, typeof(${m.typeName}) },`)
}

registryLines.push('        };')
registryLines.push('')
registryLines.push('        private static readonly Dictionary<Type, MsgId> TypeToId = new Dictionary<Type, MsgId>')
registryLines.push('        {')

for (const m of msgTypeMappings) {
  registryLines.push(`            { typeof(${m.typeName}), MsgId.${m.key} },`)
}

registryLines.push('        };')
registryLines.push('')
registryLines.push('        /// <summary>只读枚举全部已注册的协议消息映射，供自动化自检遍历</summary>')
registryLines.push('        public static IReadOnlyDictionary<MsgId, Type> AllMappings => IdToType;')
registryLines.push('')
registryLines.push('        /// <summary>按 MsgId 查找对应的 protobuf-net 协议实体类型</summary>')
registryLines.push('        public static bool TryGetType(MsgId msgId, out Type messageType)')
registryLines.push('        {')
registryLines.push('            return IdToType.TryGetValue(msgId, out messageType);')
registryLines.push('        }')
registryLines.push('')
registryLines.push('        /// <summary>按协议实体 Type 查找对应的 MsgId</summary>')
registryLines.push('        public static bool TryGetMsgId(Type messageType, out MsgId msgId)')
registryLines.push('        {')
registryLines.push('            return TypeToId.TryGetValue(messageType, out msgId);')
registryLines.push('        }')
registryLines.push('')
registryLines.push('        /// <summary>按泛型协议类型查找对应的 MsgId</summary>')
registryLines.push('        public static bool TryGetMsgId<T>(out MsgId msgId)')
registryLines.push('        {')
registryLines.push('            return TypeToId.TryGetValue(typeof(T), out msgId);')
registryLines.push('        }')
registryLines.push('    }')
registryLines.push('}')
registryLines.push('')

fs.mkdirSync(outDir, { recursive: true })
const outModelsPath = path.join(outDir, 'ProtoModels.cs')
const outRegistryPath = path.join(outDir, 'ProtoMsgRegistry.cs')
fs.writeFileSync(outModelsPath, modelLines.join('\n'), 'utf8')
fs.writeFileSync(outRegistryPath, registryLines.join('\n'), 'utf8')

console.log(
  `[protobuf] 生成 HybridCLR protobuf-net 协议完成: ${outDir} (${enums.length} 个枚举, ${messages.length} 个消息类, ${msgTypeMappings.length} 条路由映射)`,
)
