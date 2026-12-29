#!/usr/bin/env bash
# 在 Linux 服务器上安装、切换、检查并回滚 Fantasy-Next 服务端版本。
set -euo pipefail

# 固定部署目录和服务名，与 systemd 模板及部署文档保持一致。
APP_ROOT="/opt/fpsgame"
RELEASES_DIR="$APP_ROOT/releases"
CURRENT_LINK="$APP_ROOT/current"
ENV_DIR="/etc/fpsgame"
ENV_FILE="$ENV_DIR/server.env"
UNIT_FILE="/etc/systemd/system/fpsgame.service"
SERVICE="fpsgame"
PORT="20000"
RUN_USER="fpsgame"

# 运行参数由 deploy.ps1 或人工命令显式提供。
ACTION="deploy"
TAR=""
UNIT=""
KEEP=5
TARGET_VERSION=""

usage() {
  cat <<'EOF'
用法：
  sudo bash deploy-remote.sh --tar <server.tar.gz> [--unit <fpsgame.service>] [--keep <N>]
  sudo bash deploy-remote.sh --rollback [--version <release-id>] [--keep <N>]

说明：
  --tar       新版本发布包
  --unit      安装或更新 systemd 单元模板
  --rollback  切换到上一版本或 --version 指定的版本
  --keep      保留最近版本数；0 表示不清理，默认 5
EOF
}

# 输出错误并立即退出，避免部署在未知状态下继续。
fail() {
  echo "[deploy] 错误：$*" >&2
  exit 1
}

# 解析显式参数并检查参数值是否完整。
while [[ $# -gt 0 ]]; do
  case "$1" in
    --tar)
      [[ $# -ge 2 ]] || fail "--tar 缺少文件路径"
      TAR="$2"
      shift 2
      ;;
    --unit)
      [[ $# -ge 2 ]] || fail "--unit 缺少文件路径"
      UNIT="$2"
      shift 2
      ;;
    --rollback)
      ACTION="rollback"
      shift
      ;;
    --version)
      [[ $# -ge 2 ]] || fail "--version 缺少版本目录名"
      TARGET_VERSION="$2"
      shift 2
      ;;
    --keep)
      [[ $# -ge 2 ]] || fail "--keep 缺少保留数量"
      KEEP="$2"
      shift 2
      ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      fail "未知参数：$1"
      ;;
  esac
done

# 部署管理命令需要 root、systemd、网络检查与日志工具。
[[ $EUID -eq 0 ]] || fail "请使用 sudo 运行本脚本"
for command in systemctl ss journalctl tar; do
  command -v "$command" >/dev/null 2>&1 || fail "缺少命令：$command"
done
[[ "$KEEP" =~ ^[0-9]+$ ]] || fail "--keep 必须是非负整数"
[[ -f "$ENV_FILE" ]] || fail "缺少 $ENV_FILE，请先按文档配置环境文件"
[[ ! -L "$APP_ROOT" ]] ||
  fail "$APP_ROOT 仍是旧部署软链接；请先在维护窗口停止旧服务并按文档备份旧目录后重试"

if [[ "$ACTION" == "deploy" ]]; then
  [[ -n "$TAR" && -f "$TAR" ]] || fail "发布包不存在：${TAR:-<未提供>}"
  [[ -z "$TARGET_VERSION" ]] || fail "--version 只能用于 --rollback"
  if [[ -n "$UNIT" ]]; then
    [[ -f "$UNIT" ]] || fail "systemd 单元模板不存在：$UNIT"
  fi
else
  [[ -z "$TAR" ]] || fail "--tar 不能与 --rollback 同时使用"
  [[ -z "$UNIT" ]] || fail "--unit 不能与 --rollback 同时使用"
fi

# 创建专用运行账号和根目录，发布文件保持 root 所有并由服务只读执行。
ensure_runtime() {
  getent group "$RUN_USER" >/dev/null 2>&1 || groupadd --system "$RUN_USER"
  id -u "$RUN_USER" >/dev/null 2>&1 || useradd \
    --system \
    --gid "$RUN_USER" \
    --home-dir "$APP_ROOT" \
    --shell /usr/sbin/nologin \
    "$RUN_USER"

  install -d -m 755 "$APP_ROOT" "$RELEASES_DIR"
  install -d -m 700 "$ENV_DIR"
}

# 安装或更新 systemd 单元，并确保开机自启。
install_unit() {
  [[ -n "$UNIT" ]] || return 0

  tr -d '\r' < "$UNIT" > "$UNIT_FILE"
  chown root:root "$UNIT_FILE"
  chmod 644 "$UNIT_FILE"
  systemctl daemon-reload
  systemctl enable "$SERVICE" >/dev/null
  echo "[deploy] 已安装 $UNIT_FILE"
}

# 规范化文本脚本并设置可执行位，兼容 Windows 生成的发布包。
prepare_release() {
  local release_dir="$1"
  sed -i 's/\r$//' \
    "$release_dir/run-server.sh" \
    "$release_dir/fpsgame.service" \
    "$release_dir/server.env.example"
  chmod 755 "$release_dir/Game.Server" "$release_dir/run-server.sh"
}

# 检查发布包必需的运行文件，缺任一文件都拒绝切换版本。
validate_release() {
  local release_dir="$1"
  local required=(
    "Game.Server"
    "Fantasy.jsonc"
    "Fantasy.schema.json"
    "Data/Levels/FantasyArena.json"
    "run-server.sh"
    "fpsgame.service"
    "server.env.example"
  )

  for relative_path in "${required[@]}"; do
    if [[ ! -e "$release_dir/$relative_path" ]]; then
      echo "[deploy] 发布包缺少文件：$relative_path" >&2
      return 1
    fi
  done
}

# 读取 current 当前指向的真实版本目录。
current_target() {
  if [[ -L "$CURRENT_LINK" ]]; then
    readlink -f "$CURRENT_LINK" 2>/dev/null || true
  fi
}

# 原子切换 current 软链接到指定版本目录。
switch_current() {
  ln -sfn "$1" "$CURRENT_LINK"
}

# 等待 systemd、UDP 20000 和启动日志同时满足，避免只看进程存在。
wait_for_health() {
  local start_time="$1"
  local attempt

  for attempt in $(seq 1 20); do
    if systemctl is-active --quiet "$SERVICE"; then
      if ss -lunp 2>/dev/null | grep -E "[:.]${PORT}[[:space:]]" >/dev/null; then
        if journalctl -u "$SERVICE" --since "@$start_time" -n 200 --no-pager 2>/dev/null |
            grep -F "Startup Complete" >/dev/null; then
          return 0
        fi
      fi
    fi
    sleep 0.5
  done

  return 1
}

# 记录本次重启时间，重启服务并执行三项健康检查。
restart_and_check() {
  local start_time
  start_time="$(date +%s)"
  systemctl restart "$SERVICE" || return 1
  wait_for_health "$start_time"
}

# 输出版本、进程、端口和最近日志，便于定位启动失败原因。
show_failure_logs() {
  echo "[deploy] 服务健康检查失败，最近日志如下：" >&2
  systemctl status "$SERVICE" --no-pager -l >&2 || true
  journalctl -u "$SERVICE" -n 80 --no-pager >&2 || true
  ss -lunp 2>/dev/null | grep ":${PORT}" >&2 || true
}

# 按保留数量清理旧版本，但始终保护当前版本和回滚版本。
prune_versions() {
  local current_dir="$1"
  local previous_dir="$2"
  local current_name previous_name
  local versions=()
  local index name

  (( KEEP > 0 )) || return 0
  mapfile -t versions < <(
    find "$RELEASES_DIR" -mindepth 1 -maxdepth 1 -type d -printf '%f\n' | sort -r
  )
  (( ${#versions[@]} > KEEP )) || return 0

  current_name="$(basename "$current_dir")"
  previous_name=""
  if [[ -n "$previous_dir" ]]; then
    previous_name="$(basename "$previous_dir")"
  fi

  for ((index = KEEP; index < ${#versions[@]}; index++)); do
    name="${versions[$index]}"
    [[ "$name" == "$current_name" ]] && continue
    [[ -n "$previous_name" && "$name" == "$previous_name" ]] && continue
    echo "[deploy] 清理旧版本：$name"
    rm -rf -- "$RELEASES_DIR/$name"
  done
}

# 解压新包并切换版本；健康检查失败时自动恢复上一可用版本。
deploy_release() {
  local release_id release_dir previous_dir
  release_id="$(date -u +%Y%m%d-%H%M%S)"
  release_dir="$RELEASES_DIR/$release_id"
  if [[ -e "$release_dir" ]]; then
    release_dir="$RELEASES_DIR/${release_id}-$$"
  fi
  previous_dir="$(current_target)"

  mkdir -p "$release_dir"
  if ! tar --no-same-owner -xzf "$TAR" -C "$release_dir"; then
    rm -rf -- "$release_dir"
    fail "解压发布包失败"
  fi

  prepare_release "$release_dir"
  if ! validate_release "$release_dir"; then
    rm -rf -- "$release_dir"
    fail "发布包校验失败"
  fi

  switch_current "$release_dir"
  echo "[deploy] 已切换 current -> $release_dir"
  if restart_and_check; then
    echo "[deploy] 新版本启动成功：$(basename "$release_dir")"
    prune_versions "$release_dir" "$previous_dir"
    return 0
  fi

  show_failure_logs
  if [[ -n "$previous_dir" && -d "$previous_dir" && "$previous_dir" != "$release_dir" ]]; then
    echo "[deploy] 自动恢复到上一版本：$previous_dir"
    switch_current "$previous_dir"
    restart_and_check || echo "[deploy] 上一版本也未能通过健康检查" >&2
  fi
  fail "新版本部署失败"
}

# 选择上一版本或显式版本目录，并在回滚后执行同一套健康检查。
rollback_release() {
  local versions=()
  local current_dir current_name target_name previous_target index

  mapfile -t versions < <(
    find "$RELEASES_DIR" -mindepth 1 -maxdepth 1 -type d -printf '%f\n' | sort -r
  )
  (( ${#versions[@]} > 0 )) || fail "没有可用于回滚的版本目录"

  current_dir="$(current_target)"
  current_name=""
  if [[ -n "$current_dir" ]]; then
    current_name="$(basename "$current_dir")"
  fi

  target_name="$TARGET_VERSION"
  if [[ -n "$target_name" ]]; then
    [[ "$target_name" != */* && "$target_name" != "." && "$target_name" != ".." ]] ||
      fail "--version 必须是单个版本目录名"
    [[ -d "$RELEASES_DIR/$target_name" ]] || fail "指定版本不存在：$target_name"
  elif [[ -z "$current_name" ]]; then
    target_name="${versions[0]}"
  else
    for ((index = 0; index < ${#versions[@]}; index++)); do
      if [[ "${versions[$index]}" == "$current_name" ]]; then
        (( index + 1 < ${#versions[@]} )) || fail "当前版本已是最早版本，没有更早版本可回滚"
        target_name="${versions[$((index + 1))]}"
        break
      fi
    done
    [[ -n "$target_name" ]] || fail "当前版本不在 releases 目录中，请使用 --version 显式指定"
  fi

  [[ "$target_name" != "$current_name" ]] || fail "目标版本已经是当前版本"
  previous_target="$CURRENT_LINK"
  if [[ -n "$current_dir" ]]; then
    previous_target="$current_dir"
  fi

  switch_current "$RELEASES_DIR/$target_name"
  echo "[deploy] 回滚 current -> $RELEASES_DIR/$target_name"
  if restart_and_check; then
    echo "[deploy] 回滚成功：$target_name"
    return 0
  fi

  show_failure_logs
  if [[ -n "$current_dir" && -d "$current_dir" ]]; then
    echo "[deploy] 回滚目标失败，恢复原版本：$previous_target"
    switch_current "$current_dir"
    restart_and_check || echo "[deploy] 原版本也未能通过健康检查" >&2
  fi
  fail "回滚失败"
}

# 先准备运行环境并安装单元，再按动作执行部署或回滚。
ensure_runtime
install_unit

case "$ACTION" in
  deploy)
    deploy_release
    ;;
  rollback)
    rollback_release
    ;;
esac
