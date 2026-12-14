"""One anonymous Instaloader session. stdin/stdout carry one JSON object per line."""
import itertools
import json
import math
import re
import sys
import time

import truststore

truststore.inject_into_ssl()
import instaloader


class WaitRequired(Exception):
    pass


class RateController(instaloader.RateController):
    def sleep(self, secs):
        # Release the caller during long waits. The same session retains its limits.
        if secs > 3:
            raise WaitRequired(math.ceil(secs))
        super().sleep(secs)


def coauthors(node):
    authors = node.get("coauthor_producers")
    return [user["username"] for user in authors] if isinstance(authors, list) else None


def timeline(loader, name):
    if not re.fullmatch(r"[a-z0-9_][a-z0-9_.]{0,29}", name):
        raise ValueError("invalid listing")
    profile = instaloader.Profile.from_username(loader.context, name)
    posts = profile.get_posts()
    # Instaloader 4.16.1 normally fetches one detail per node. Keep the raw
    # timeline nodes and disable its newest-post comparison (requires Post).
    if not hasattr(posts, "_node_wrapper") or not hasattr(posts, "_is_first"):
        raise RuntimeError("unsupported iterator")
    posts._node_wrapper = lambda node: node
    posts._is_first = None
    return posts


def listing(loader, target, count, cursors):
    name, _, start = target.partition(":")
    offset = int(start or 0)
    if not 1 <= count <= 50 or not 0 <= offset <= 5000:
        raise ValueError("invalid page")
    now = time.monotonic()
    for key in list(cursors):
        if cursors[key][0] <= now:
            del cursors[key]
    # Keep only the live iterator, never a copy of earlier pages.
    previous = cursors.pop(name, None)
    if previous and offset and previous[1] == offset:
        posts = previous[2]
    else:
        posts = timeline(loader, name)
        for _ in itertools.islice(posts, offset):
            pass
    nodes = list(itertools.islice(posts, count))
    if len(nodes) == count:
        cursors[name] = (now + 600, offset + count, posts)
    return [
        dict(id=str(node["pk"]), shortcode=node["code"], owner=node["user"]["username"],
             caption=(node.get("caption") or {}).get("text"), mediaType=node.get("media_type"),
             coauthors=coauthors(node))
        for node in nodes
    ]


def detail(loader, code):
    if not re.fullmatch(r"[A-Za-z0-9_-]{1,64}", code):
        raise ValueError("invalid shortcode")
    node = instaloader.Post.from_shortcode(loader.context, code)._node
    fields = ("id", "shortcode", "display_url", "display_resources", "dimensions",
              "is_video", "video_url", "copyright_blocked")

    def asset(item, raw=None):
        result = {key: item[key] for key in fields if key in item}
        # Logged-out sidecar edges may expose IDs only on the raw carousel.
        if (raw or item).get("pk") is not None:
            result["id"] = str((raw or item)["pk"])
        return result

    result = asset(node)
    result["owner"] = {"username": (node.get("owner") or {}).get("username")}
    result["coauthors"] = coauthors(node)
    result["caption"] = next((edge["node"]["text"] for edge in
                              (node.get("edge_media_to_caption") or {}).get("edges", [])), None)
    result["taken_at_timestamp"] = node.get("taken_at_timestamp")
    if node.get("edge_sidecar_to_children"):
        edges = node["edge_sidecar_to_children"]["edges"]
        raw = node.get("carousel_media") or []
        result["edge_sidecar_to_children"] = {
            "edges": [{"node": asset(edge["node"], raw[i] if len(raw) == len(edges) else None)}
                      for i, edge in enumerate(edges)]
        }
    return result


def main():
    with instaloader.Instaloader(quiet=True, max_connection_attempts=1, request_timeout=18,
                                 rate_controller=RateController) as loader:
        cursors = {}
        for line in sys.stdin:
            try:
                request = json.loads(line)
                if request["operation"] == "list":
                    data = listing(loader, request["target"], request["count"], cursors)
                elif request["operation"] == "detail":
                    data = detail(loader, request["target"])
                else:
                    raise ValueError("invalid operation")
                response = {"data": data}
            except WaitRequired as exc:
                response = {"wait": exc.args[0]}
            except instaloader.exceptions.TooManyRequestsException:
                response = {"error": "RateLimited"}
            except instaloader.exceptions.ConnectionException as exc:
                # Page requests and wrapped GraphQL errors can both surface as ConnectionException.
                limited = isinstance(exc.__cause__, instaloader.exceptions.TooManyRequestsException) or str(exc).startswith("429 ")
                response = {"error": "RateLimited" if limited else type(exc).__name__}
            except Exception as exc:
                response = {"error": type(exc).__name__}
            print(json.dumps(response, ensure_ascii=True), flush=True)


if __name__ == "__main__":
    main()
