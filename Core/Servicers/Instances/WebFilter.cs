using Core.Librarys;
using Core.Librarys.Browser;
using Core.Servicers.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Core.Servicers.Instances
{
    public class WebFilter : IWebFilter
    {
        private readonly IAppConfig _appConfig;
        private List<string> _ignoreURLCache;
        //  默认忽略的规则
        private readonly string[] _ignoreRegexArr = { "^chrome://(.*)", "^edge://(.*)", "^view-source:(.*)" };
        public WebFilter(IAppConfig appConfig_)
        {
            _appConfig = appConfig_;
        }

        public void Init()
        {
            _ignoreURLCache = new List<string>();
            _appConfig.ConfigChanged += _appConfig_ConfigChanged;
        }

        private void _appConfig_ConfigChanged(Models.Config.ConfigModel oldConfig, Models.Config.ConfigModel newConfig)
        {
            if (oldConfig.Behavior.IgnoreURLList != newConfig.Behavior.IgnoreURLList)
            {
                _ignoreURLCache.Clear();
            }
        }

        public bool IsIgnore(string url_)
        {
            if (string.IsNullOrEmpty(url_))
            {
                return true;
            }

            if (_ignoreURLCache.Contains(url_))
            {
                return true;
            }

            if (IsDomainIgnore(url_))
            {
                _ignoreURLCache.Add(url_);
                return true;
            }

            if (IsRegexIgnore(url_))
            {
                _ignoreURLCache.Add(url_);
                return true;
            }

            return false;
        }

        public bool IsDomainIgnore(string url_)
        {
            url_ = UrlHelper.GetDomain(url_);

            var config = _appConfig.GetConfig();
            var ignoreURLList = config.Behavior.IgnoreURLList;

            return ignoreURLList.Contains(url_);
        }

        public bool IsRegexIgnore(string url_)
        {
            var config = _appConfig.GetConfig();
            var ignoreURLList = config.Behavior.IgnoreURLList;

            //  从正则表达式验证过滤
            var regexList = ignoreURLList.Where(m => Regex.IsMatch(m, @"[\*|\$|\!|\(|\)|\{|\\|\[|\^|\|]")).ToList();
            regexList.AddRange(_ignoreRegexArr);

            foreach (string reg in regexList)
            {
                if (RegexHelper.IsMatch(url_, reg))
                {
                    return true;
                }
            }

            return false;
        }

        public bool TestIgnore(string url_, out string domain_, out string matchedRule_)
        {
            domain_ = string.Empty;
            matchedRule_ = string.Empty;
            if (string.IsNullOrWhiteSpace(url_))
            {
                matchedRule_ = "空地址（默认忽略）";
                return true;
            }

            string trimmed = url_.Trim();
            domain_ = UrlHelper.GetDomain(trimmed);

            var config = _appConfig.GetConfig();
            var ignoreURLList = config?.Behavior?.IgnoreURLList ?? new List<string>();

            if (!string.IsNullOrEmpty(domain_) && ignoreURLList.Contains(domain_))
            {
                matchedRule_ = $"域名精确匹配：{domain_}";
                return true;
            }

            var regexList = ignoreURLList.Where(m => Regex.IsMatch(m, @"[\*|\$|\!|\(|\)|\{|\\|\[|\^|\|]")).ToList();
            foreach (string reg in regexList)
            {
                if (RegexHelper.IsMatch(trimmed, reg))
                {
                    matchedRule_ = $"自定义正则：{reg}";
                    return true;
                }
            }

            foreach (string reg in _ignoreRegexArr)
            {
                if (RegexHelper.IsMatch(trimmed, reg))
                {
                    matchedRule_ = $"内置系统规则：{reg}";
                    return true;
                }
            }

            return false;
        }
    }
}
