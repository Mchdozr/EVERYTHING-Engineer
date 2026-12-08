import React from 'react';
import { Sparkles, Zap, Shield, Users } from 'lucide-react';
import { useLanguage } from '../../contexts/LanguageContext';

const AboutView: React.FC = () => {
  const { t } = useLanguage();
  
  const features = [
    {
      icon: <Sparkles className="text-[#F8D74B]" size={32} />,
      title: t('about.aiPowered'),
      description: t('about.aiDescription')
    },
    {
      icon: <Zap className="text-[#F8D74B]\" size={32} />,
      title: t('about.lightningFast'),
      description: t('about.fastDescription')
    },
    {
      icon: <Shield className="text-[#F8D74B]" size={32} />,
      title: t('about.securePrivate'),
      description: t('about.securityDescription')
    },
    {
      icon: <Users className="text-[#F8D74B]\" size={32} />,
      title: t('about.builtForEveryone'),
      description: t('about.everyoneDescription')
    }
  ];

  return (
    <div className="p-8 max-w-5xl mx-auto">
      <div className="text-center mb-12">
        <h1 className="text-4xl font-bold mb-4">{t('about.title')}</h1>
        <p className="text-xl text-gray-400">
          {t('about.subtitle')}
        </p>
      </div>

      <div className="grid grid-cols-1 md:grid-cols-2 gap-8 mb-12">
        {features.map((feature, index) => (
          <div
            key={index}
            className="bg-[#222222] p-6 rounded-xl border border-[#333333] hover:border-[#F8D74B] transition-colors duration-300"
          >
            <div className="mb-4">{feature.icon}</div>
            <h3 className="text-xl font-semibold mb-2">{feature.title}</h3>
            <p className="text-gray-400">{feature.description}</p>
          </div>
        ))}
      </div>

      <div className="bg-[#222222] p-8 rounded-xl border border-[#333333] hover:border-[#F8D74B] transition-colors duration-300">
        <h2 className="text-2xl font-bold mb-6">{t('about.ourMission')}</h2>
        <p className="text-gray-300 leading-relaxed mb-6">
          {t('about.missionText1')}
        </p>
        <p className="text-gray-300 leading-relaxed">
          {t('about.missionText2')}
        </p>
      </div>
    </div>
  );
};

export default AboutView;