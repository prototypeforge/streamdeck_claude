#!/usr/bin/env bash
# Claude Code hook: drops one small JSON file per event for the Stream Deck plugin.
# Must stay silent (stdout of some hooks is fed back to Claude) and always exit 0.
D='__EVENTS_DIR__'
[ -d "$D" ] || exit 0
LC_ALL=C
in=$(cat)

# get KEY -> R = raw (still JSON-escaped) string value of the first "KEY":"..." in the input
get() {
  local re="\"$1\":[[:space:]]*\"(([^\"\\\\]|\\\\.)*)\""
  if [[ $in =~ $re ]]; then R=${BASH_REMATCH[1]}; else R=; fi
}

get hook_event_name;   ev=$R
get session_id;        sid=$R
[ -n "$ev" ] && [ -n "$sid" ] || exit 0
get cwd;               cwd=$R
get agent_id;          aid=$R
get agent_type;        atype=$R
get notification_type; ntype=$R
tool=
[ "$ev" = PostToolUse ] && { get tool_name; tool=$R; }
# How this session was started: "claude-desktop" for the desktop app, "cli" for a terminal.
entry=${CLAUDE_CODE_ENTRYPOINT:-}
entry=${entry//[^a-zA-Z0-9_-]/}
msg=
[ "$ev" = Notification ] && { get message; msg=$R; }

# The session title lives in the transcript. Scan all of it on the rare events and
# only its tail on tool events, so a title that appears mid-turn shows up quickly.
title=
find_title() {
  title=$(grep -o '"customTitle":"\(\\.\|[^"\\]\)*"' 2>/dev/null | tail -n 1)
  title=${title#\"customTitle\":\"}
  title=${title%\"}
}
get transcript_path
tp=${R//\\\\/\\}
if [ -n "$tp" ] && [ -f "$tp" ]; then
  case $ev in
    SessionStart|UserPromptSubmit|Stop) find_title < "$tp" ;;
    PostToolUse) [ -z "$aid" ] && find_title < <(tail -c 400000 "$tp" 2>/dev/null) ;;
  esac
fi

ts=$(date +%s%N 2>/dev/null)
case $ts in *N|'') ts=$(date +%s)000 ;; *) ts=${ts%??????} ;; esac

tmp="$D/.$ts-$$.tmp"
printf '{"ts":%s,"event":"%s","session":"%s","cwd":"%s","agent_id":"%s","agent_type":"%s","ntype":"%s","message":"%s","title":"%s","tool":"%s","entry":"%s"}\n' \
  "$ts" "$ev" "$sid" "$cwd" "$aid" "$atype" "$ntype" "$msg" "$title" "$tool" "$entry" > "$tmp" 2>/dev/null \
  && mv -f "$tmp" "$D/$ts-$$.json" 2>/dev/null
exit 0
