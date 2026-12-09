namespace EtheriT.Coker.Application.SiteCrawl;

// 網站匯入用的內建版面（使用者 2026-12-01 決定寫死在程式，不再找「文章匯入目錄」「匯入用文章樣板」用途的元件）。
// 每個站匯入出來都長這樣，要調整由使用者匯入後自行修改。
internal static class SiteBuiltInTemplates
{
    // 文章列表頁：catalog_frame 由 SiteArticleImporter.BuildListPageHtml 填 data-dirid／data-diridname。
    internal const string ArticleDirectoryHtml =
        """
        <div class="container edit_lock">
          <div data-shownum="24" class="frame type_change_frame catalog_frame my-5 allowedit">
            <div btn_text="1" btn_grid="1" btn_list="1" class="d-flex justify-content-end switch_control allowedit">
              <button class="btn_text d-flex bg-transparent border-0 align-items-center mx-1 text-black-50 allowedit"><span class="material-symbols-outlined fs-5 me-1">list</span><span data-i18n="GridText">文字</span></button>
              <button class="btn_grid d-flex bg-transparent border-0 align-items-center mx-1 allowedit"><span class="material-symbols-outlined fs-5 me-1">grid_on</span><span data-i18n="GridImage">圖片</span></button>
              <button class="btn_list d-flex bg-transparent border-0 align-items-center mx-1 text-black-50 allowedit"><span class="material-symbols-outlined fs-5 me-1">view_list</span><span data-i18n="GridImageAndText">圖文</span></button>
            </div>
            <div class="catalog content row row-cols-sm-4 hover-outside hover_mask gx-0">
              <div class="templatecontent d-none">
                <div class="template p-2 py-3">
                  <div class="col hover_protrude_scale bg-white p-2 position-sticky box-shadow type2 hover-dark">
                    <a data-text="詳細介紹" data-link-value="" data-link-type="link" target="_self" title="連結至：詳細介紹" class="text-black"><figure class="d-flex justify-content-center flex-column mb-0 h-100 max-h">
                      <div class="image_frame d-flex flex-grow-1 justify-content-center align-items-center w-100">
                        <img src="data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSIxMDAiIHZpZXdCb3g9IjAgMCAyNCAyNCIgc3R5bGU9ImZpbGw6IHJnYmEoMCwwLDAsMC4xNSk7IHRyYW5zZm9ybTogc2NhbGUoMC43NSkiPgogICAgICAgIDxwYXRoIGQ9Ik04LjUgMTMuNWwyLjUgMyAzLjUtNC41IDQuNSA2SDVtMTYgMVY1YTIgMiAwIDAgMC0yLTJINWMtMS4xIDAtMiAuOS0yIDJ2MTRjMCAxLjEuOSAyIDIgMmgxNGMxLjEgMCAyLS45IDItMnoiPjwvcGF0aD4KICAgICAgPC9zdmc+" class="image gjs-plh-image img-fluid"/>
                      </div>
                      <figcaption class="w-100 position-relative pb1">
                        <div class="title m-0 fs-5 fw-bold p-2 align-itmes-center type1-title"></div>
                        <p class="description mt-1 overflow-hidden p-2 type2-content d-none"></p>
                        <div class="more-btn position-absolute d-none d-flex justify-content-center align-items-center">
                          <div class="fas fa-angle-right"></div>
                        </div>
                        <div class="date d-flex justify-content-end align-items-center p-2 d-none"></div>
                        <div data-i18n="Detail" class="more text-end mt-1 d-none">詳細介紹</div>
                      </figcaption>
                    </figure></a>
                  </div>
                </div>
              </div>
            </div>
            <nav aria-label="Catalog Page">
              <ul class="page_btn d-flex justify-content-center my-5 pagination">
                <li class="page-item btn_prev">
                  <button class="page-link text-black"><i class="fa-solid fa-angle-left"></i></button>
                </li>
                <li class="page-item btn_next">
                  <button class="page-link text-black"><i class="fa-solid fa-angle-right"></i></button>
                </li>
              </ul>
            </nav>
          </div>
        </div>
        """;

    internal const string ArticleDirectoryCss =
        """
        .type_change_frame > .catalog .image_frame img.image{width:100%;height:100%;}
        """;

    // 相簿文章（舊站 #modalOfSwiper）：swiper-slide 是範本，由 SiteImportTemplates.BuildGalleryArticle 依圖片數量複製；
    // .article_title／.introduction_title／.introduction_area 由 FillSlots 填入，舊站沒有對應內容時整個移除；
    // 縮圖由前台 SwiperInit 依主圖產生，.six_thumbs 的 wrapper 留空。
    internal const string ArticleGalleryHtml =
        """
        <div class="import-gallery container">
          <div class="row mb-4">
            <div class="col content">
              <div class="contentTitle mb-3">
                <span class="d-inline-block fw-bold p-2 article_title"></span>
              </div>
              <div>
                <div class="my-3 mx-0 hover_inside_scale">
                  <div class="float-block">
                    <div class="one_swiper_thumbs picture-category edit_lock">
                      <div class="swiper d-flex">
                        <div class="swiper-wrapper align-self-center">
                          <div class="swiper-slide image_link_slide d-flex align-self-center templatecontent">
                            <a href="#SwiperModal" title="" target="_self" data-link-value="#SwiperModal" data-link-type="link" class="w-100"><span class="enlarge-icon material-symbols-outlined"><span class="material-symbols-outlined enlarge-icon">zoom_out_map</span></span><img alt="" src="" class="gjs-plh-image"/></a>
                          </div>
                        </div>
                        <div class="swiper_button_prev start-0 position-absolute top-50 translate-middle-y">
                          <button class="align-items-center bg-dark bg-opacity-25 border-0 d-flex justify-content-center rounded-circle swiper_btn_circle_small text-opacity-75 text-white"><span class="material-symbols-outlined">navigate_before</span></button>
                        </div>
                        <div class="swiper_button_next end-0 position-absolute top-50 translate-middle-y">
                          <button class="align-items-center bg-dark bg-opacity-25 border-0 d-flex justify-content-center rounded-circle swiper_btn_circle_small text-opacity-75 text-white"><span class="material-symbols-outlined">navigate_next</span></button>
                        </div>
                      </div>
                      <div class="six_thumbs swiper-thumbs">
                        <div class="swiper-wrapper"></div>
                      </div>
                    </div>
                  </div>
                  <div class="mb-3">
                    <div class="introduction_title fw-bold mb-3"></div>
                    <div class="introduction_area"></div>
                  </div>
                </div>
                <div data-import-role="article-content"></div>
              </div>
            </div>
          </div>
        </div>
        """;

    // 沒套相簿版面的文章的標題列，和相簿版面的 .contentTitle 同樣式。
    internal const string ArticleTitleCss =
        """
        .import-article-title{border-bottom:#ccc solid 2px;}
        .import-article-title > span{font-size:1.5rem;border-bottom:#B73925 solid 3px;margin-bottom:2px;}
        """;

    internal const string ArticleGalleryCss =
        """
        .import-gallery .content > .contentTitle{border-bottom:#ccc solid 2px;}
        .import-gallery .content > .contentTitle > span{font-size:1.5rem;border-bottom:#B73925 solid 3px;margin-bottom:2px;}
        .import-gallery .introduction_title{font-size:1.5rem;}
        .import-gallery .introduction_area{font-size:17px;}
        .import-gallery .one_swiper_thumbs .swiper{border:1px solid #c2c2c2;}
        .import-gallery .one_swiper_thumbs .swiper .swiper-slide img{height:100%;width:100%;object-fit:contain;z-index:1;}
        .import-gallery .one_swiper_thumbs > .swiper .swiper-wrapper{transform:translate3d(0px, 0px, 0px);}
        .import-gallery .one_swiper_thumbs .swiper-slide a{display:flex;justify-content:center;align-items:center;}
        .import-gallery .one_swiper_thumbs .swiper-slide:hover .enlarge-icon{opacity:1;}
        .import-gallery .six_thumbs{margin-top:15px;overflow:hidden;}
        .import-gallery .six_thumbs > .swiper-wrapper{align-items:center;}
        .import-gallery .six_thumbs .swiper-slide{text-align:center;position:relative;border:1px solid #c2c2c2;height:0;padding-bottom:calc((100% - 50px) / 6);}
        .import-gallery .six_thumbs .swiper-slide img{cursor:pointer;object-fit:cover;height:100%;width:100%;position:absolute;top:50%;left:50%;transform:translate(-50%, -50%);}
        .import-gallery .enlarge-icon{position:absolute;left:50%;top:50%;transform:translate(-50%, -50%);z-index:2;font-size:56px;color:#f2f2f2;opacity:0;transition:opacity 0.3s ease;pointer-events:none;font-variation-settings:'FILL' 0, 'wght' 400, 'GRAD' 0, 'opsz' 48;}
        .import-gallery .float-block{float:left;margin:0 40px 25px 0;width:calc(100% / 3 + 40px);max-width:95vw;height:auto;}
        @media (max-width:1400px){.import-gallery .one_swiper_thumbs .swiper .swiper-slide img{max-height:400px;}}
        @media (max-width:1200px){.import-gallery .one_swiper_thumbs .swiper .swiper-slide img{max-height:500px !important;}}
        @media (max-width:1024px){.import-gallery .float-block{width:50%;}}
        @media (max-width:992px){.import-gallery .one_swiper_thumbs .swiper .swiper-slide img{max-height:522px !important;}}
        @media (max-width:768px){.import-gallery .one_swiper_thumbs .swiper .swiper-slide img{max-height:383px !important;}.import-gallery .float-block{width:100%;}}
        @media (max-width:576px){.import-gallery .one_swiper_thumbs .swiper .swiper-slide img{max-height:unset !important;}}
        """;
}
