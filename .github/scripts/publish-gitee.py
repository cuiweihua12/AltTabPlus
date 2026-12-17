#!/usr/bin/env python3
"""把发布附件同步到 Gitee 发行版（Release）。

既供 GitHub Actions 在出包后自动调用，也可在本地手工补同步同一版本。

用法（在仓库根目录执行）：
    GITEE_TOKEN=xxxx python3 .github/scripts/publish-gitee.py \
        --tag v28.0.1 \
        --notes docs/release-notes-v28.md \
        --branch main \
        --file dist/AltTabPlus-x64.exe \
        --file dist/AltTabPlus-arm64.exe

环境变量：
    GITEE_TOKEN   必填。Gitee 私人令牌（access_token）。
    GITEE_OWNER   可选。仓库所属空间，默认 blithesome。
    GITEE_REPO    可选。仓库路径，默认 alt-tab-plus。

行为：
    1) 若该 tag 在 Gitee 上已有发行版，直接复用，不重复创建；
    2) 否则新建发行版（tag 不存在时由 Gitee 依据 target_commitish 自动创建）；
    3) 逐个上传附件，已存在同名附件则跳过，支持断点式重跑；
    4) 全程打印进度，任一附件上传失败则以非零码退出，便于 CI 感知。
"""

import argparse
import json
import mimetypes
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid

API_ROOT = "https://gitee.com/api/v5/repos/{owner}/{repo}"
UPLOAD_TIMEOUT = 1800  # 大附件上传给足时间


def build_base(owner, repo):
    return API_ROOT.format(owner=owner, repo=repo)


def http(method, url, data=None, headers=None, timeout=120):
    """发一个请求，返回 (status, raw_bytes)。HTTP 错误也当结果返回，不抛异常。"""
    req = urllib.request.Request(url, data=data, method=method)
    for key, value in (headers or {}).items():
        req.add_header(key, value)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            return resp.status, resp.read()
    except urllib.error.HTTPError as exc:
        return exc.code, exc.read()


def auth_q(token):
    return urllib.parse.urlencode({"access_token": token})


def find_release(base, token, tag):
    """查该 tag 的发行版；没有则返回 None。"""
    url = "{0}/releases/tags/{1}?{2}".format(
        base, urllib.parse.quote(tag, safe=""), auth_q(token))
    status, raw = http("GET", url)
    if status != 200:
        return None
    try:
        data = json.loads(raw.decode("utf-8"))
    except (ValueError, UnicodeDecodeError):
        return None
    if isinstance(data, dict) and data.get("id"):
        return data
    return None


def create_release(base, token, tag, branch, notes):
    """新建发行版，返回其 id；失败返回 None 并打印原因。"""
    payload = json.dumps({
        "access_token": token,
        "tag_name": tag,
        "name": tag,
        "body": notes,
        "target_commitish": branch,
        "prerelease": False,
    }, ensure_ascii=False).encode("utf-8")
    status, raw = http("POST", "{0}/releases".format(base), data=payload,
                       headers={"Content-Type": "application/json; charset=utf-8"})
    text = raw.decode("utf-8", "replace")
    if status in (200, 201):
        try:
            return json.loads(text).get("id")
        except ValueError:
            print("!! 创建发行版后无法解析响应：{0}".format(text[:300]))
            return None
    print("!! 创建发行版失败 HTTP {0}: {1}".format(status, text[:300]))
    return None


def existing_attachments(base, token, release_id):
    """返回该发行版已有附件的文件名集合。"""
    url = "{0}/releases/{1}/attach_files?{2}".format(base, release_id, auth_q(token))
    status, raw = http("GET", url)
    if status != 200:
        return set()
    try:
        items = json.loads(raw.decode("utf-8"))
    except (ValueError, UnicodeDecodeError):
        return set()
    names = set()
    if isinstance(items, list):
        for item in items:
            if isinstance(item, dict) and item.get("name"):
                names.add(item["name"])
    return names


def upload_attachment(base, token, release_id, path):
    """以 multipart 方式上传一个文件，返回 True/False。"""
    name = os.path.basename(path)
    size = os.path.getsize(path)
    boundary = "----AltTabPlusGitee{0}".format(uuid.uuid4().hex)
    ctype = mimetypes.guess_type(name)[0] or "application/octet-stream"

    header = (
        "--{b}\r\n"
        "Content-Disposition: form-data; name=\"file\"; filename=\"{n}\"\r\n"
        "Content-Type: {c}\r\n\r\n"
    ).format(b=boundary, n=name, c=ctype).encode("utf-8")
    trailer = "\r\n--{0}--\r\n".format(boundary).encode("utf-8")

    with open(path, "rb") as handle:
        content = handle.read()
    body = header + content + trailer

    url = "{0}/releases/{1}/attach_files?{2}".format(base, release_id, auth_q(token))
    started = time.time()
    status, raw = http("POST", url, data=body, headers={
        "Content-Type": "multipart/form-data; boundary={0}".format(boundary),
    }, timeout=UPLOAD_TIMEOUT)
    text = raw.decode("utf-8", "replace")
    cost = time.time() - started
    if status in (200, 201):
        print("   ok  {0}  ({1:.1f} MB, {2:.0f}s)".format(
            name, size / 1048576.0, cost))
        return True
    print("   !!  {0} 上传失败 HTTP {1}: {2}".format(name, status, text[:300]))
    return False


def main():
    parser = argparse.ArgumentParser(description="同步发布附件到 Gitee 发行版")
    parser.add_argument("--tag", required=True, help="版本标签，例如 v28.0.1")
    parser.add_argument("--notes", help="发行说明 Markdown 文件路径")
    parser.add_argument("--branch", default="main", help="标签不存在时的目标分支")
    parser.add_argument("--file", action="append", default=[], help="要上传的附件，可重复")
    args = parser.parse_args()

    token = os.environ.get("GITEE_TOKEN", "").strip()
    if not token:
        print("::  未提供 GITEE_TOKEN，跳过 Gitee 同步（仅 GitHub 侧发布）。")
        return 0

    owner = os.environ.get("GITEE_OWNER", "blithesome").strip() or "blithesome"
    repo = os.environ.get("GITEE_REPO", "alt-tab-plus").strip() or "alt-tab-plus"
    base = build_base(owner, repo)

    missing = [p for p in args.file if not os.path.isfile(p)]
    if missing:
        print("!! 以下附件不存在：{0}".format(", ".join(missing)))
        return 3

    print("== 同步 {0} 到 {1}/{2} ==".format(args.tag, owner, repo))

    notes = ""
    if args.notes and os.path.isfile(args.notes):
        with open(args.notes, "r", encoding="utf-8") as handle:
            notes = handle.read()

    release = find_release(base, token, args.tag)
    if release:
        release_id = release.get("id")
        print("   复用已有发行版 id={0}".format(release_id))
    else:
        print("   未找到发行版，新建中…")
        release_id = create_release(base, token, args.tag, args.branch, notes)
        if not release_id:
            return 4
        print("   已创建发行版 id={0}".format(release_id))

    have = existing_attachments(base, token, release_id)
    if have:
        print("   已有附件：{0}".format(", ".join(sorted(have))))

    failed = 0
    for path in args.file:
        name = os.path.basename(path)
        if name in have:
            print("   跳过 {0}（已存在）".format(name))
            continue
        if not upload_attachment(base, token, release_id, path):
            failed += 1

    if failed:
        print("!! 完成，但有 {0} 个附件未上传成功。".format(failed))
        return 5
    print("== 同步完成 ==")
    return 0


if __name__ == "__main__":
    sys.exit(main())
