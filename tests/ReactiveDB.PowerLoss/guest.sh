#!/bin/bash
# R07 guest agent. Runs as root inside a disposable Fedora Cloud virtual machine started by ReactiveDB.PowerLoss.
# The seed medium holds this script, config (MODE, PROFILE, FS, COMMITS, EVERY) and the Native AOT guest workload.
set -u
seed=/run/r07-seed
. "$seed/config"
install -m 0755 "$seed/guest" /usr/local/bin/r07-guest
mkdir -p /mnt/r07

if [ "$MODE" = run ]; then
  ack=/dev/virtio-ports/ack
  device=/dev/disk/by-id/virtio-test
  udevadm settle
  mount "$device" /mnt/r07 || { echo "FAIL mount" > "$ack"; exit 1; }
  mkdir -p /mnt/r07/db && sync
  echo "READY $(uname -r) $FS" > "$ack"
  exec /usr/local/bin/r07-guest "run$PROFILE" /mnt/r07/db/app.rdb "$COMMITS" "$EVERY" "$ack"
fi

exec 3<>/dev/virtio-ports/ctl
echo "READY $(uname -r) $(rpm -q e2fsprogs xfsprogs | tr '\n' ' ')" >&3
while read -r command serial fs <&3; do
  [ "$command" = CHECK ] || continue
  device=""
  for attempt in $(seq 1 200); do
    udevadm settle
    device=$(lsblk -ndo PATH,SERIAL | awk -v s="$serial" '$2 == s { print $1 }')
    [ -n "$device" ] && break
    sleep 0.1
  done
  if [ -z "$device" ]; then
    echo "STATE $serial device=missing" >&3
    continue
  fi
  mount -t "$fs" "$device" /mnt/r07 2>/dev/null
  mounted=$?
  result="RESULT open=unmounted"
  if [ "$mounted" -eq 0 ]; then
    result=$(timeout 120 /usr/local/bin/r07-guest "check$PROFILE" /mnt/r07/db/app.rdb 2>&1 | tail -n 1 | tr -d '\r')
    umount /mnt/r07
  fi
  if [ "$fs" = xfs ]; then
    xfs_repair -n "$device" > /dev/null 2>&1
  else
    e2fsck -fn "$device" > /dev/null 2>&1
  fi
  checked=$?
  echo "STATE $serial mount=$mounted fsck=$checked $result" >&3
done
