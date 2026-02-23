using Microsoft.AspNetCore.Mvc;
using HpNetwork.Api.Dtos;

namespace HpNetwork.Api.Controllers
{
    [ApiController]
    [Route("api/home")]
    public class HomeController : ControllerBase
    {
        [HttpGet]
        public ActionResult<HomeDto> Get()
        {
            var home = new HomeDto
            {
                News = new List<NewsItemDto>
                {
                    new NewsItemDto
                    {
                        Id = "1",
                        Title = "モーニング娘。'26/Juice=Juice 最新CD発売記念 直筆サイン入り特典ポスタープレゼント(2/21札幌・カナモトホール)のお知らせ",
                        Date = DateTime.UtcNow,
                        Category = new List<string>
                        {
    "Morning Musume",
    "Juice=Juice"
},
                        Url = "/news/1"
                    },

                    new NewsItemDto
                    {
                        Id = "2",
                        Title = "東京・大阪・名古屋にてSpotifyの屋外広告が決定！",
                        Date = DateTime.UtcNow,
                        Category = new List<string>
                        {
    "Hello! Project"
},
                        Url = "/news/1"
                    }
                },

                Events = new List<EventItemDto>
                {
                    new EventItemDto
                    {
                        Id = "1",
                        Title = "【11/13更新】Juice=Juice 20thシングル『四の五の言わず颯(さっ)と別れてあげた / 盛れ！ミ・アモーレ』発売記念＜グループ・2ショットチェキ撮影会・個別一言サイン会・個別ランダムチェキサイン会・グループお話し会・個別お話し会＞追加受付のお知らせ",
                        Date = DateTime.UtcNow.AddDays(7),
                        Category = new List<string>
                        {
    "Morning Musume",
    "Juice=Juice"
                        },
                        Url = "/events/1"
                    },

                    new EventItemDto
                    {
                        Id = "2",
                        Title = "モーニング娘。'26弓桁朱琴「明治安田J2・J3百年構想リーグ ジュビロ磐田 vs 福島ユナイテッドFC戦」ゲスト出演のお知らせ",
                        Date = DateTime.UtcNow.AddDays(7),
                        Category = new List<string>
                        {
    "Morning Musume"
                        },
                        Url = "/events/1"
                    }
                },

                Releases = new List<ReleaseItemDto>
                {
                    new ReleaseItemDto
                    {
                        Id = "1",
                        Title = "BEYOOOOONDS 3rd",
                        ReleaseDate = DateTime.UtcNow.AddDays(30),
                        Category = new List<string>
                        {
    "BEYOOOOONDS"
                        },
                        ReleaseType = "Album",
                        Url = "/releases/1",
                        CoverImageUrl = "https://static.wikia.nocookie.net/helloproject/images/4/44/BEYOOOOONDS3rd-r.jpg"
                    },

                    new ReleaseItemDto
                    {
                        Id = "2",
                        Title = "OCHA NORMA 2025 LIVE at BUDOKAN ～#OCHAnnel～",
                        ReleaseDate = DateTime.UtcNow.AddDays(30),
                        Category = new List<string>
                        {
    "OCHA NORMA"
                        },
                        ReleaseType = "BD",
                        Url = "/releases/1",
                        CoverImageUrl = "https://cdn.helloproject.com/img/release/o/308ce34f69841034b72fe6cb04762bccbd4cf000.jpg"
                    }
                }
            };

            return Ok(home);
        }
    }
}
