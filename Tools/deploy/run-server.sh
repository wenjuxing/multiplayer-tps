#!/usr/bin/env bash
# 检查生产环境变量并启动 Fantasy-Next 单进程服务端。
set -euo pipefail

# 解析发布目录，确保从任意工作目录启动都能找到配置和可执行文件。
APP_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

# 对外地址缺失时立即失败，避免 Fantasy 用空值解析生产拓扑。
if [[ -z "${FPSGAME_OUTER_IP:-}" ]]; then
  echo "[deploy] 缺少环境变量 FPSGAME_OUTER_IP，拒绝启动服务端。" >&2
  exit 1
fi

# 使用 exec 让 systemd 直接接收服务端进程和退出信号。
exec "$APP_DIR/Game.Server" \
  -m Release \
  -p 1 \
  -c "$APP_DIR/Fantasy.jsonc"
